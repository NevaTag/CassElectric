using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using Photon.Voice.PUN;
using Photon.Voice.Unity;
using PlayFab;
using PlayFab.ClientModels;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

namespace CassPrototype
{
    // CASS'S PROTOTYPE networking layer.
    //  - PlayFab: device login (LoginWithCustomID) using a persisted custom id.
    //  - Photon PUN: connect, CUSTOM ROOM (exact name), RANDOM ROOM (random 4-letter code),
    //    room player list, text chat over a reliable Photon event.
    //  - Photon Voice (PUN integration): auto joins the room's voice channel and
    //    transmits through the primary Recorder; MUTE just flips Recorder.TransmitEnabled.
    // The configured Photon App ID and PlayFab Title ID live in the constants below and
    // are serialized on the NETWORK component in SampleScene. Blank or legacy FILL_...
    // values self-heal to those configured ids.
    public class CassNetwork : MonoBehaviour,
        IConnectionCallbacks, IMatchmakingCallbacks, IInRoomCallbacks, IOnEventCallback
    {
        // Configured Photon Realtime App ID (Photon Dashboard > app > App ID). Same id works for Voice.
        public const string PhotonAppIdPlaceholder = "f4123351-594f-4b52-92e4-722a1b789ff0";
        // Configured PlayFab Title ID (PlayFab Game Manager > title > Title ID).
        public const string PlayFabTitleIdPlaceholder = "7900B";
        // Legacy scene/inspector placeholder strings that self-heal to the configured ids.
        public const string LegacyPhotonAppId = "FILL_PHOTON_APP_ID";
        public const string LegacyPlayFabTitleId = "FILL_PLAYFAB_TITLE_ID";

        public const string CodeChars = "BCDFGHJKLMNPQRSTVWXYZ";
        public const int RoomCodeLength = 4;
        public const int MaxRoomNameLength = 20;
        public const int MaxChatLength = 100;
        public const int MaxChatLog = 60;

        const string RandomRoomProperty = "rc";
        const byte ChatEventCode = 42;
        public const byte PositionEventCode = 43;
        public const byte ScooterEventCode = 44;
        public const byte OwnerEventCode = 45;
        // Only this PlayFab account sees the OWNER HUD button and passes the
        // receiver-side check on every owner action event.
        public const string OwnerPlayFabId = "63EDF734EFF13B7F";
        public const string PlayerPlayFabIdPropKey = "pf";
        public const string PlayerOwnerPropKey = "ow";
        public const string PlayerUpgradePropKey = "up";
        public const string BanListPrefKey = "cass.bans";
        public const string MuteListPrefKey = "cass.muted";
        public const int MaxOwnerCashGrant = 10000000;
        public const string CustomIdPrefKey = "cass.playfab.customid";
        public const string LegacyCustomIdPrefKey = "cass.playfab.customid.legacy";
        public const string DeviceIdPrefKey = "cass.device.id";
        public const string PlayFabIdPrefKey = "cass.playfab.id";
        public const string OwnerFlagPrefKey = "cass.owner";
        public const string CloudCashKey = "cash";
        public const string CloudLevelKey = "level";
        public const string CloudXpKey = "xp";
        // Parts the rider bought in the store, and the last virtual-currency balance
        // this device pushed, so two devices can never double-count the same cash.
        public const string CloudUpgradesKey = "upgrades";
        public const string CloudUpgradeEquipKey = "upgradeequip";
        public const string CloudCashMirrorKey = "cashmirror";
        // Cosmetics owned CSV, worn set (tag|hat|skin|hue), and the quest state blob.
        public const string CloudCosmeticsKey = "cosmetics";
        public const string CloudCosmeticEquipKey = "cosmeticequip";
        public const string CloudQuestsKey = "quests";
        public const string CloudOwnerKey = "owner";
        // Grant keys edited in PlayFab Game Manager > Players > User Data. The client
        // consumes them once and clears them, so a grant works even when the title's
        // legacy economy APIs are unavailable (PlayFab Evaluation Mode).
        public const string CloudGrantCashKey = "grantcash";
        public const string CloudGrantCosmeticsKey = "grantcosmetics";
        const string GrantCashAppliedPrefKey = "cass.playfab.grantcash.applied";
        // PlayFab virtual currency the wallet mirrors. PlayFab currency codes are
        // exactly two uppercase letters - create CS in Game Manager > Economy > Currency.
        public const string CashCurrencyCode = "CS";
        // Legacy v1 catalog the cosmetic items live in (Game Manager > Catalogs (Legacy)).
        public const string CosmeticsCatalogVersion = "Cosmetics";
        public const string CashMirrorPrefKey = "cass.playfab.cashmirror";

        // One room member's latest broadcast transform, consumed by the HUD minimap and
        // anything else that needs to know where the other riders are.
        public struct RemotePlayerInfo
        {
            public int ActorNumber;
            public string NickName;
            public Vector3 Position;
            public float Yaw;
            public float LastSeen;
        }

        // One room member's scooter + rider state. The bay index is derived from the
        // Photon actor number, so it is authoritative without a handshake: the server
        // issues actor numbers and every client lands on the same bay for the same
        // player. Consumed by CassScooterSpawner to drive the remote proxies.
        public struct RemoteScooterInfo
        {
            public int ActorNumber;
            public int Slot;
            public Vector3 ScooterPosition;
            public float ScooterYaw;
            public Vector3 PlayerPosition;
            public float PlayerYaw;
            public float LastSeen;
        }

        [Header("NETWORK IDS - CONFIGURED")]
        [Tooltip("Photon Realtime App ID. Blank or legacy placeholder values fall back to the configured id.")]
        public string photonAppId = PhotonAppIdPlaceholder;
        [Tooltip("PlayFab Title ID. Blank or legacy placeholder values fall back to the configured id.")]
        public string playFabTitleId = PlayFabTitleIdPlaceholder;
        [Tooltip("Connect to PlayFab / Photon automatically on Start.")]
        public bool autoConnect = true;
        public string appVersion = "1.0";
        public int maxPlayersPerRoom = 8;

        // Global switch used by offline smoke runs so batch tests never dial live servers.
        public static bool AutoConnectEnabled = true;

        [Header("VOICE (Photon Voice / PUN)")]
        public PunVoiceClient voiceClient;
        public Recorder voiceRecorder;

        [Header("PLAYER SYNC")]
        [Tooltip("World transform broadcast to the room and shown on other players' minimaps.")]
        public Transform positionSource;
        [Tooltip("Position broadcasts per second while in a room.")]
        public float positionSendHz = 10f;
        public readonly List<RemotePlayerInfo> RemotePlayers = new List<RemotePlayerInfo>();
        public readonly List<RemoteScooterInfo> RemoteScooters = new List<RemoteScooterInfo>();

        public bool IsPhotonConfigured { get { return IsRealId(photonAppId); } }
        public bool IsPlayFabConfigured { get { return IsRealId(playFabTitleId); } }
        public bool OnlineEnabled { get { return IsPhotonConfigured; } }

        public string Status { get; private set; }
        public string LocalPlayerName { get; private set; }
        public string PlayFabId { get; private set; }
        public bool IsPlayFabLoggedIn { get; private set; }
        public bool LastAccountNewlyCreated { get; private set; }
        public int PlayFabLoginAttempts { get; private set; }
        public int CloudLoadSuccesses { get; private set; }
        public int CloudSaveSuccesses { get; private set; }
        public int CloudSaveFailures { get; private set; }
        public string CloudStatus { get; private set; } = "OFFLINE";
        // PlayFab CASH virtual-currency mirror state, surfaced by the store panel.
        public int CashSyncPushes { get; private set; }
        public int CashSyncFailures { get; private set; }
        public int LastCashSynced { get; private set; }
        public int LastCashBalance { get; private set; }
        public int InventoryGrants { get; private set; }
        public int CurrencyBalanceReads { get; private set; }
        public int PurchasesSynced { get; private set; }
        public int PurchaseFailures { get; private set; }
        public string LastPurchaseStatus { get; private set; } = "NONE";
        public bool LegacyEconomyBlocked { get { return legacyEconomyBlocked; } }
        public string CashSyncStatus { get; private set; } = "OFFLINE";
        public string LastLoginError { get; private set; } = "";
        public bool LoginBlockedByPlayerCreation { get; private set; }
        public bool VoiceMuted { get; private set; }
        public int OwnerActionsApplied { get; private set; }
        public int RejectedOwnerEvents { get; private set; }
        public int OwnerCashGrants { get; private set; }
        public int OwnerCosmeticGrants { get; private set; }
        public int OwnerPartGrants { get; private set; }
        public string LastOwnerAction { get; private set; } = "";
        public bool SelfKickedByOwner { get; private set; }
        public bool IsOwner { get { return IsPlayFabLoggedIn && IsOwnerPlayFabId(PlayFabId); } }
        // Persisted device-locked id: derived from SystemInfo.deviceUniqueIdentifier so
        // every launch (and cache clear with the same browser/device) resolves to the
        // SAME PlayFab account, instead of minting a fresh random player per visit.
        public string CustomId { get { return GetOrCreateCustomId(); } }
        public bool IsDeviceLockedId { get { return IsDeviceIdAvailable(); } }
        public bool HasLinkedAccount
        {
            get
            {
                return !string.IsNullOrEmpty(PlayerPrefs.GetString(CustomIdPrefKey, "")) &&
                       !string.IsNullOrEmpty(PlayerPrefs.GetString(PlayFabIdPrefKey, ""));
            }
        }
        public bool InRoom { get { return PhotonNetwork.InRoom; } }
        public string RoomCode
        {
            get
            {
                if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null)
                    return PhotonNetwork.CurrentRoom.Name;
                return "";
            }
        }

        public readonly List<string> ChatLog = new List<string>();
        public event Action StateChanged;
        public event Action<string> ChatLineAdded;
        // PlayFab cloud progress events (consumed by CashLevelSystem).
        public event Action<int> CashGrantReceived;
        public event Action<int, float, int> CloudProgressReceived; // level, xp, cash
        public event Action CloudProgressEmpty;
        public event Action<bool> CloudSaveCompleted;
        // Latest PlayFab virtual-currency (CS) balance read on login, or after a grant.
        public event Action<int> CloudCashBalanceReceived;

        bool callbacksRegistered;
        bool voiceAttached;
        bool connecting;
        string pendingRoom;
        bool pendingRandom;
        int randomCreateRetries;
        float positionSendTimer;
        float pruneTimer;
        bool loggingIn;
        bool forceCreateRetry;
        bool saveInFlight;
        bool savePending;
        int pendingCash;
        int pendingLevel;
        float pendingXp;
        bool cashInFlight;
        bool cashPending;
        int pendingCashSync;
        int cashInFlightValue;
        bool cashCurrencyMissing;
        bool legacyEconomyBlocked;
        int purchasesInFlight;
        int currencyCheckInFlight;
        // Photon auto-reconnect: a dropped socket (tab backgrounded, Wi-Fi blip) is
        // re-dialled and the last room is rejoined instead of stranding the player.
        bool reconnectPending;
        float reconnectTimer;
        int reconnectAttempts;
        string lastRoom = "";
        bool rejoinOnMaster;
        readonly HashSet<string> bannedPlayFabIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> mutedPlayFabIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<int> mutedActorNumbers = new HashSet<int>();
        readonly HashSet<int> explicitMutedActors = new HashSet<int>();
        float voiceMuteTimer;

        static readonly RaiseEventOptions OthersOnly = new RaiseEventOptions { Receivers = ReceiverGroup.Others };

        void Awake()
        {
            NormalizeIds();
            Status = "OFFLINE";
            VoiceMuted = false;
            LocalPlayerName = BuildLocalPlayerName();
            PlayFabId = PlayerPrefs.GetString(PlayFabIdPrefKey, "");
            LoadModerationLists();
            ScooterUpgrades.Changed += PublishLocalIdentity;
            PhotonNetwork.NickName = LocalPlayerName;
            if (positionSource == null)
            {
                PlayerController pc = FindFirstObjectByType<PlayerController>();
                if (pc != null) positionSource = pc.transform;
            }
            SetupVoice();
        }

        void Start()
        {
            Connect();
        }

        void OnDestroy()
        {
            UnregisterCallbacks();
            ScooterUpgrades.Changed -= PublishLocalIdentity;
            if (voiceRecorder != null) voiceRecorder.TransmitEnabled = false;
            RemotePlayers.Clear();
            RemoteScooters.Clear();
        }

        void Update()
        {
            if (!PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom == null)
            {
                TickReconnect();
                if (RemotePlayers.Count > 0) RemotePlayers.Clear();
                if (RemoteScooters.Count > 0) RemoteScooters.Clear();
                if (mutedActorNumbers.Count > 0) mutedActorNumbers.Clear();
                if (explicitMutedActors.Count > 0) explicitMutedActors.Clear();
                positionSendTimer = 0f;
                return;
            }

            if (positionSource != null && PhotonNetwork.LocalPlayer != null)
            {
                positionSendTimer -= Time.unscaledDeltaTime;
                if (positionSendTimer <= 0f)
                {
                    positionSendTimer = 1f / Mathf.Max(1f, positionSendHz);
                    SendLocalPosition();
                }
            }

            pruneTimer -= Time.unscaledDeltaTime;
            if (pruneTimer <= 0f)
            {
                pruneTimer = 0.5f;
                float now = Time.unscaledTime;
                for (int i = RemotePlayers.Count - 1; i >= 0; i--)
                {
                    RemotePlayerInfo r = RemotePlayers[i];
                    bool stale = now - r.LastSeen > 5f;
                    bool gone = PhotonNetwork.CurrentRoom.GetPlayer(r.ActorNumber, false) == null;
                    bool self = PhotonNetwork.LocalPlayer != null && r.ActorNumber == PhotonNetwork.LocalPlayer.ActorNumber;
                    if (r.ActorNumber <= 0 || self || stale || gone) RemotePlayers.RemoveAt(i);
                }
            }

            if (mutedPlayFabIds.Count > 0 || mutedActorNumbers.Count > 0)
            {
                voiceMuteTimer -= Time.unscaledDeltaTime;
                if (voiceMuteTimer <= 0f)
                {
                    voiceMuteTimer = 0.5f;
                    ApplyVoiceMutes();
                }
            }
        }

        void SendLocalPosition()
        {
            if (positionSource == null) return;
            Vector3 p = positionSource.position;
            Hashtable payload = new Hashtable(4);
            payload["x"] = p.x;
            payload["y"] = p.y;
            payload["z"] = p.z;
            payload["yaw"] = positionSource.eulerAngles.y;
            try
            {
                PhotonNetwork.RaiseEvent(PositionEventCode, payload, OthersOnly, SendOptions.SendUnreliable);
            }
            catch (Exception)
            {
                // Socket dropped between the InRoom check and the send; next Update retries.
            }
        }

        // Rider + scooter transform in one event. object[] keeps the payload small:
        // 8 floats, unreliable, 10 Hz - the proxies interpolate by snapping, which is
        // invisible at this rate for an arcade prototype.
        public bool SendScooterState(int slot, Vector3 scooterPos, float scooterYaw, Vector3 playerPos, float playerYaw)
        {
            if (!PhotonNetwork.InRoom || PhotonNetwork.LocalPlayer == null) return false;
            object[] payload =
            {
                slot,
                scooterPos.x, scooterPos.y, scooterPos.z, scooterYaw,
                playerPos.x, playerPos.y, playerPos.z, playerYaw
            };
            try
            {
                return PhotonNetwork.RaiseEvent(ScooterEventCode, payload, OthersOnly, SendOptions.SendUnreliable);
            }
            catch (Exception)
            {
                return false;
            }
        }

        void HandleScooterEvent(int sender, object customData)
        {
            object[] data = customData as object[];
            if (data == null || data.Length < 9 || sender <= 0) return;
            if (PhotonNetwork.LocalPlayer != null && sender == PhotonNetwork.LocalPlayer.ActorNumber) return;

            int slot;
            float sx, sy, sz, syaw, px, py, pz, pyaw;
            if (!TryInt(data[0], out slot)) return;
            if (!TryFloat(data[1], out sx) || !TryFloat(data[2], out sy) || !TryFloat(data[3], out sz) || !TryFloat(data[4], out syaw)) return;
            if (!TryFloat(data[5], out px) || !TryFloat(data[6], out py) || !TryFloat(data[7], out pz) || !TryFloat(data[8], out pyaw)) return;
            if (!Finite(sx) || !Finite(sy) || !Finite(sz) || !Finite(syaw) ||
                !Finite(px) || !Finite(py) || !Finite(pz) || !Finite(pyaw)) return;

            float now = Time.unscaledTime;
            for (int i = 0; i < RemoteScooters.Count; i++)
            {
                if (RemoteScooters[i].ActorNumber != sender) continue;
                RemoteScooterInfo r = RemoteScooters[i];
                r.Slot = slot;
                r.ScooterPosition = new Vector3(sx, sy, sz);
                r.ScooterYaw = syaw;
                r.PlayerPosition = new Vector3(px, py, pz);
                r.PlayerYaw = pyaw;
                r.LastSeen = now;
                RemoteScooters[i] = r;
                return;
            }

            RemoteScooters.Add(new RemoteScooterInfo
            {
                ActorNumber = sender,
                Slot = slot,
                ScooterPosition = new Vector3(sx, sy, sz),
                ScooterYaw = syaw,
                PlayerPosition = new Vector3(px, py, pz),
                PlayerYaw = pyaw,
                LastSeen = now
            });
        }

        static bool Finite(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }

        static bool TryInt(object raw, out int value)
        {
            value = 0;
            if (raw == null) return false;
            if (raw is int) { value = (int)raw; return true; }
            if (raw is short) { value = (short)raw; return true; }
            if (raw is byte) { value = (byte)raw; return true; }
            try { value = Convert.ToInt32(raw); return true; }
            catch (Exception) { return false; }
        }

        void RemoveRemotePlayer(int actorNumber)
        {
            for (int i = RemotePlayers.Count - 1; i >= 0; i--)
                if (RemotePlayers[i].ActorNumber == actorNumber) RemotePlayers.RemoveAt(i);
        }

        void OnValidate()
        {
            NormalizeIds();
        }

        // Keeps user-entered ids but replaces blank or legacy "FILL_..." strings with the
        // configured ids so a scene saved with placeholders never stays offline.
        public void NormalizeIds()
        {
            photonAppId = ConfiguredId(photonAppId, PhotonAppIdPlaceholder);
            playFabTitleId = ConfiguredId(playFabTitleId, PlayFabTitleIdPlaceholder);
        }

        static string ConfiguredId(string value, string fallback)
        {
            if (string.IsNullOrEmpty(value)) return fallback;
            string trimmed = value.Trim();
            if (trimmed.Length == 0) return fallback;
            if (trimmed.StartsWith("FILL", StringComparison.OrdinalIgnoreCase)) return fallback;
            return trimmed;
        }

        static bool IsRealId(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            string trimmed = id.Trim();
            if (trimmed.Length < 4) return false;
            return !trimmed.StartsWith("FILL", StringComparison.OrdinalIgnoreCase);
        }

        string BuildLocalPlayerName()
        {
            string saved = PlayerPrefs.GetString("cass.playerName", "");
            if (!string.IsNullOrEmpty(saved)) return saved;
            string name = "RIDER" + UnityEngine.Random.Range(1000, 9999);
            PlayerPrefs.SetString("cass.playerName", name);
            return name;
        }

        // Device-locked custom id: "CASS-" + 16 hex of SHA-256(deviceUniqueIdentifier).
        // Same PC + browser profile always maps to the same PlayFab player; the old
        // random per-run id is moved aside to LegacyCustomIdPrefKey rather than reused.
        static string DeriveDeviceCustomId()
        {
            string raw = null;
            try { raw = SystemInfo.deviceUniqueIdentifier; }
            catch (Exception) { raw = null; }
            if (string.IsNullOrEmpty(raw)) return null;
            raw = raw.Trim();
            if (raw.Length < 4 || string.Equals(raw, "n/a", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(raw, "unknown", StringComparison.OrdinalIgnoreCase))
                return null;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes("cass-prototype|" + raw));
                System.Text.StringBuilder sb = new System.Text.StringBuilder("CASS-");
                for (int i = 0; i < 8; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        bool IsDeviceIdAvailable()
        {
            return !string.IsNullOrEmpty(DeriveDeviceCustomId());
        }

        string GetOrCreateCustomId()
        {
            string deviceId = DeriveDeviceCustomId();
            string stored = PlayerPrefs.GetString(CustomIdPrefKey, "");
            if (!string.IsNullOrEmpty(deviceId))
            {
                if (!string.Equals(stored, deviceId, StringComparison.Ordinal))
                {
                    if (!string.IsNullOrEmpty(stored))
                        PlayerPrefs.SetString(LegacyCustomIdPrefKey, stored);
                    PlayerPrefs.SetString(DeviceIdPrefKey, SystemInfo.deviceUniqueIdentifier);
                    PlayerPrefs.SetString(CustomIdPrefKey, deviceId);
                    PlayerPrefs.Save();
                }
                return deviceId;
            }
            if (!string.IsNullOrEmpty(stored)) return stored;
            string id = "CASS-" + Guid.NewGuid().ToString("N").Substring(0, 16);
            PlayerPrefs.SetString(CustomIdPrefKey, id);
            PlayerPrefs.Save();
            return id;
        }

        void SetupVoice()
        {
            if (voiceClient == null) voiceClient = GetComponentInChildren<PunVoiceClient>(true);
            if (voiceRecorder == null) voiceRecorder = GetComponentInChildren<Recorder>(true);
            if (voiceClient == null) voiceClient = gameObject.AddComponent<PunVoiceClient>();
            if (voiceRecorder == null) voiceRecorder = gameObject.AddComponent<Recorder>();
            if (voiceClient.PrimaryRecorder == null) voiceClient.PrimaryRecorder = voiceRecorder;
            voiceClient.AutoConnectAndJoin = true;
            voiceClient.UsePunAppSettings = true;
            voiceClient.UsePunAuthValues = true;
            if (voiceClient.SpeakerPrefab == null)
            {
                Transform tpl = transform.Find("VOICE_SPEAKER_PREFAB");
                if (tpl != null) voiceClient.SpeakerPrefab = tpl.gameObject;
            }
            // Recorder stays detached until a PUN room is joined so offline play never
            // touches the microphone. Recording starts when the voice room is joined.
            voiceRecorder.RecordWhenJoined = true;
            voiceRecorder.RecordingEnabled = false;
            voiceRecorder.TransmitEnabled = !VoiceMuted;
        }

        void AttachVoiceRecorder()
        {
            if (voiceAttached || voiceClient == null || voiceRecorder == null) return;
            voiceAttached = true;
            voiceRecorder.RecordWhenJoined = true;
            voiceRecorder.RecordingEnabled = false;
            voiceClient.AddRecorder(voiceRecorder);
            if (voiceClient.ClientState == ClientState.Joined) voiceRecorder.RecordingEnabled = true;
            voiceRecorder.TransmitEnabled = !VoiceMuted;
        }

        // ---------------- connection ----------------

        public void Connect()
        {
            NormalizeIds();
            if (!AutoConnectEnabled || !autoConnect)
            {
                SetStatus("OFFLINE - AUTO CONNECT OFF");
                return;
            }
            // Register BEFORE the PlayFab call so an early Photon callback is never missed.
            RegisterCallbacks();
            // PlayFab cloud sync only needs the PlayFab title id; Photon rooms need both ids.
            if (IsPlayFabConfigured)
                LoginPlayFab();
            else
                Debug.Log("[CASS] PlayFab Title ID is still the placeholder - skipping PlayFab login.");

            if (!OnlineEnabled)
            {
                if (IsPlayFabConfigured)
                {
                    SetStatus("OFFLINE - FILL PHOTON APP ID FOR ROOMS");
                    AddSystemLine("OFFLINE ROOMS - ADD YOUR PHOTON APP ID TO GO ONLINE (PLAYFAB SYNC ACTIVE)");
                }
                else
                {
                    SetStatus("OFFLINE - FILL PHOTON APP ID + PLAYFAB TITLE ID");
                    AddSystemLine("OFFLINE MODE - ADD YOUR PHOTON APP ID AND PLAYFAB TITLE ID TO GO ONLINE");
                }
                Debug.Log("[CASS] Network offline: placeholders still in place. Photon='" + photonAppId + "' PlayFab='" + playFabTitleId + "'");
                return;
            }

            ConnectPhoton();
        }

        // Builds the login request from the persisted device id. A returning player
        // (stored custom id + stored PlayFabId) logs straight into the same account with
        // CreateAccount=false; only a first-ever login creates an account. If that
        // account is ever missing, OnPlayFabLoginError retries once with forceCreate,
        // reusing the SAME custom id so no second identity is invented.
        public LoginWithCustomIDRequest BuildLoginRequest(bool forceCreateAccount = false)
        {
            return new LoginWithCustomIDRequest
            {
                CustomId = GetOrCreateCustomId(),
                CreateAccount = forceCreateAccount || !HasLinkedAccount
            };
        }

        void LoginPlayFab(bool forceCreate = false)
        {
            if (loggingIn) return;
            loggingIn = true;
            PlayFabLoginAttempts++;
            LastLoginError = "";
            LoginBlockedByPlayerCreation = false;
            PlayFabSettings.staticSettings.TitleId = playFabTitleId.Trim();
            LoginWithCustomIDRequest request = BuildLoginRequest(forceCreate);
            Debug.Log("[CASS] PlayFab login request customId=" + request.CustomId + " createAccount=" + request.CreateAccount);
            PlayFabClientAPI.LoginWithCustomID(request, OnPlayFabLoginSuccess, OnPlayFabLoginError);
        }

        void OnPlayFabLoginSuccess(LoginResult result)
        {
            loggingIn = false;
            forceCreateRetry = false;
            LastLoginError = "";
            LoginBlockedByPlayerCreation = false;
            ApplyLoginResult(result);
            RequestCloudProgress();
            AddSystemLine("PLAYFAB CONNECTED - PROGRESS SYNCED TO ACCOUNT");
            RaiseState();
        }

        // Applies a successful login: stores the PlayFab id and keeps the custom id
        // that produced it. Exposed so the smoke test can exercise login state offline.
        public void ApplyLoginResult(LoginResult result)
        {
            IsPlayFabLoggedIn = result != null && !string.IsNullOrEmpty(result.PlayFabId);
            PlayFabId = IsPlayFabLoggedIn ? result.PlayFabId : "";
            LastAccountNewlyCreated = result != null && result.NewlyCreated;
            if (!IsPlayFabLoggedIn)
            {
                CloudStatus = "LOGIN FAILED";
                return;
            }

            PlayerPrefs.SetString(CustomIdPrefKey, GetOrCreateCustomId());
            PlayerPrefs.SetString(PlayFabIdPrefKey, PlayFabId);
            PlayerPrefs.Save();
            PublishLocalIdentity();
            CloudStatus = "LOADING PROGRESS";
            Debug.Log("[CASS] PlayFab login OK, PlayFabId=" + PlayFabId +
                      " newlyCreated=" + LastAccountNewlyCreated +
                      " customId=" + GetOrCreateCustomId());
            RaiseState();
        }

        // Clears the in-memory session (stored custom id / PlayFab id stay on disk so
        // the next launch logs into the same account).
        public void ClearLoginState()
        {
            IsPlayFabLoggedIn = false;
            loggingIn = false;
            forceCreateRetry = false;
            saveInFlight = false;
            savePending = false;
            PlayFabId = PlayerPrefs.GetString(PlayFabIdPrefKey, "");
            CloudStatus = "OFFLINE";
            LastLoginError = "";
            LoginBlockedByPlayerCreation = false;
            cashInFlight = false;
            cashPending = false;
            cashCurrencyMissing = false;
            CashSyncStatus = "OFFLINE";
            PublishLocalIdentity();
            RaiseState();
        }

        // Turns a PlayFab login error into chat/panel lines the player can act on.
        // PlayerCreationDisabled (22000) is a title setting, not a bad Title ID: the
        // title 7900B API is reachable but blocks creating new accounts from clients.
        public static string[] BuildLoginFailureLines(PlayFabError error, string titleId)
        {
            string title = string.IsNullOrEmpty(titleId) ? PlayFabTitleIdPlaceholder : titleId.Trim();
            if (error != null && error.Error == PlayFabErrorCode.PlayerCreationDisabled)
            {
                return new[]
                {
                    "PLAYFAB LOGIN BLOCKED - TITLE " + title + " HAS CLIENT PLAYER CREATION DISABLED",
                    "ENABLE IT IN PLAYFAB GAME MANAGER > SETTINGS > API FEATURES > ALLOW NEW PLAYERS VIA ANONYMOUS LOGIN"
                };
            }
            if (error != null && error.Error == PlayFabErrorCode.InvalidTitleId)
                return new[] { "PLAYFAB LOGIN FAILED - INVALID TITLE ID " + title };
            if (error != null && error.Error == PlayFabErrorCode.AccountNotFound)
                return new[] { "PLAYFAB LOGIN FAILED - ACCOUNT NOT FOUND FOR SAVED CUSTOM ID" };
            string detail = error != null && !string.IsNullOrEmpty(error.ErrorMessage) ? error.ErrorMessage : "UNKNOWN ERROR";
            return new[] { "PLAYFAB LOGIN FAILED - CHECK TITLE ID " + title + " (" + detail + ")" };
        }

        void OnPlayFabLoginError(PlayFabError error)
        {
            loggingIn = false;
            if (error != null && error.Error == PlayFabErrorCode.AccountNotFound && !forceCreateRetry)
            {
                forceCreateRetry = true;
                Debug.Log("[CASS] PlayFab account missing for saved custom id - creating once with the same id.");
                LoginPlayFab(true);
                return;
            }
            forceCreateRetry = false;
            bool creationBlocked = error != null && error.Error == PlayFabErrorCode.PlayerCreationDisabled;
            LoginBlockedByPlayerCreation = creationBlocked;
            LastLoginError = error != null
                ? (string.IsNullOrEmpty(error.ErrorMessage) ? error.Error.ToString() : error.ErrorMessage)
                : "unknown error";
            CloudStatus = creationBlocked ? "LOGIN BLOCKED" : "LOGIN FAILED";
            string msg = error != null ? error.GenerateErrorReport() : "unknown error";
            Debug.LogWarning("[CASS] PlayFab login failed: " + msg);
            string[] lines = BuildLoginFailureLines(error, playFabTitleId);
            for (int i = 0; i < lines.Length; i++) AddSystemLine(lines[i]);
            RaiseState();
        }

        // ---------------- PlayFab cloud progress ----------------

        public void RequestCloudProgress()
        {
            if (!IsPlayFabLoggedIn) return;
            CloudStatus = "LOADING PROGRESS";
            GetUserDataRequest request = new GetUserDataRequest { PlayFabId = PlayFabId };
            PlayFabClientAPI.GetUserData(request, OnCloudDataLoaded, OnCloudDataError);
            RaiseState();
        }

        void OnCloudDataLoaded(GetUserDataResult result)
        {
            CloudLoadSuccesses++;
            Dictionary<string, UserDataRecord> data = result != null ? result.Data : null;

            // Parts and the last pushed currency balance are restored first: a
            // progress push below may fire immediately when the local save wins,
            // and it serialises both fields.
            UserDataRecord extra;
            if (data != null && data.TryGetValue(CloudCashMirrorKey, out extra) && extra != null &&
                !string.IsNullOrEmpty(extra.Value))
            {
                int mirror;
                if (int.TryParse(extra.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out mirror))
                    SetCashMirror(mirror);
            }
            if (data != null && data.TryGetValue(CloudUpgradesKey, out extra) && extra != null &&
                ScooterUpgrades.ImportOwnedCsv(extra.Value))
            {
                Debug.Log("[CASS] PlayFab store parts restored: " + extra.Value);
            }
            if (data != null && data.TryGetValue(CloudUpgradeEquipKey, out extra) && extra != null &&
                ScooterUpgrades.ImportEquippedCsv(extra.Value))
            {
                Debug.Log("[CASS] PlayFab fitted build restored: " + extra.Value);
            }

            // Cosmetics: grants made as PlayFab inventory items or as the "cosmetics"
            // user-data CSV both land in the local owned list. The owner flag unlocks
            // the OWNER tag for the shop owner's account.
            if (data != null && data.TryGetValue(CloudCosmeticsKey, out extra) && extra != null &&
                Cosmetics.ImportOwnedCsv(extra.Value))
            {
                Debug.Log("[CASS] PlayFab cosmetics restored: " + extra.Value);
            }
            if (data != null && data.TryGetValue(CloudCosmeticEquipKey, out extra) && extra != null &&
                Cosmetics.ImportEquipped(extra.Value))
            {
                Debug.Log("[CASS] PlayFab cosmetics equipped set restored: " + extra.Value);
            }
            bool ownerFlag = PlayerPrefs.GetInt(OwnerFlagPrefKey, 0) == 1;
            if (data != null && data.TryGetValue(CloudOwnerKey, out extra) && extra != null && extra.Value != null)
                ownerFlag = extra.Value.Trim() == "1" || string.Equals(extra.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase);
            if (ownerFlag) Cosmetics.Grant(Cosmetics.IdOwnerTag);

            // Admin grants written as User Data keys (grantcash / grantcosmetics)
            // are consumed once here, on login.
            ApplyGrants(data);

            if (data != null && data.TryGetValue(CloudQuestsKey, out extra) && extra != null &&
                Quests.ImportStateJson(extra.Value))
            {
                Debug.Log("[CASS] PlayFab quest state restored.");
            }

            int level, cash;
            float xp;
            if (TryParseCloudProgress(data, out level, out xp, out cash))
            {
                CloudStatus = "SYNCED";
                Debug.Log("[CASS] PlayFab progress loaded level=" + level + " xp=" + xp.ToString("0.0") + " cash=" + cash);
                CloudProgressReceived?.Invoke(level, xp, cash);
            }
            else
            {
                CloudStatus = "SYNCED";
                Debug.Log("[CASS] PlayFab account has no saved progress yet - uploading local save.");
                CloudProgressEmpty?.Invoke();
            }

            // After the save merge: pull the inventory, which also returns every
            // virtual-currency balance (CS grants land in the wallet via the event)
            // and unlocks any cosmetic items granted to the player.
            RequestInventory();
            RaiseState();
        }

        void OnCloudDataError(PlayFabError error)
        {
            CloudStatus = "LOAD FAILED";
            Debug.LogWarning("[CASS] PlayFab progress load failed: " + (error != null ? error.GenerateErrorReport() : "unknown error"));
            AddSystemLine("PLAYFAB PROGRESS LOAD FAILED - PLAYING FROM LOCAL SAVE");
            RaiseState();
        }

        // ---------------- PlayFab admin grants via User Data ----------------

        // Polls the grant keys without re-merging the whole save. The cosmetics panel
        // calls this while open so a grant made in Game Manager lands in a few seconds.
        public void RequestGrants()
        {
            if (!IsPlayFabLoggedIn) return;
            GetUserDataRequest request = new GetUserDataRequest { PlayFabId = PlayFabId };
            PlayFabClientAPI.GetUserData(request, OnGrantsLoaded, OnGrantsError);
        }

        void OnGrantsLoaded(GetUserDataResult result)
        {
            if (result == null) return;
            ApplyGrants(result.Data);
        }

        void OnGrantsError(PlayFabError error)
        {
            Debug.LogWarning("[CASS] PlayFab grant refresh failed: " +
                             (error != null ? error.GenerateErrorReport() : "unknown error"));
        }

        // grantcash = integer amount added once; grantcosmetics = id list (comma, pipe
        // or space separated) unlocked once. Both keys are cleared after applying.
        // The "cosmetics" CSV key is also unioned in so direct edits land immediately.
        public void ApplyGrants(Dictionary<string, UserDataRecord> data)
        {
            if (data == null) return;
            UserDataRecord rec;
            if (data.TryGetValue(CloudGrantCashKey, out rec) && rec != null && !string.IsNullOrEmpty(rec.Value))
            {
                int amount;
                if (int.TryParse(rec.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out amount) &&
                    amount > 0)
                {
                    string token = amount.ToString(CultureInfo.InvariantCulture) + "@" +
                                   rec.LastUpdated.Ticks.ToString(CultureInfo.InvariantCulture);
                    if (!string.Equals(PlayerPrefs.GetString(GrantCashAppliedPrefKey, ""), token, StringComparison.Ordinal))
                    {
                        PlayerPrefs.SetString(GrantCashAppliedPrefKey, token);
                        PlayerPrefs.Save();
                        Debug.Log("[CASS] PlayFab grantcash +" + amount + " (user data)");
                        CashGrantReceived?.Invoke(amount);
                        ClearCloudGrantKey(CloudGrantCashKey, "0");
                    }
                }
            }
            if (data.TryGetValue(CloudGrantCosmeticsKey, out rec) && rec != null && !string.IsNullOrWhiteSpace(rec.Value))
            {
                string raw = rec.Value;
                string[] parts = raw.Split(new[] { ',', '|', ';', ' ', '\n', '\r', '\t' },
                                           StringSplitOptions.RemoveEmptyEntries);
                int granted = 0;
                for (int i = 0; i < parts.Length; i++)
                {
                    string id = parts[i].Trim();
                    if (id.Length == 0 || Cosmetics.Find(id) == null) continue;
                    if (Cosmetics.Grant(id)) granted++;
                }
                if (granted > 0)
                {
                    Debug.Log("[CASS] PlayFab grantcosmetics unlocked " + granted + " item(s): " + raw);
                    SetStatus("PLAYFAB GRANT - " + granted + " COSMETIC(S) UNLOCKED");
                }
                // Unknown-only values are left in place so a typo can be corrected;
                // valid lists are cleared so they never replay on another device.
                if (granted > 0) ClearCloudGrantKey(CloudGrantCosmeticsKey, "");
            }
            if (data.TryGetValue(CloudCosmeticsKey, out rec) && rec != null && !string.IsNullOrEmpty(rec.Value) &&
                Cosmetics.ImportOwnedCsv(rec.Value))
            {
                Debug.Log("[CASS] PlayFab cosmetics restored: " + rec.Value);
            }
        }

        void ClearCloudGrantKey(string key, string clearValue)
        {
            if (!IsPlayFabLoggedIn) return;
            UpdateUserDataRequest request = new UpdateUserDataRequest
            {
                Data = new Dictionary<string, string> { { key, clearValue ?? "" } },
                Permission = UserDataPermission.Public
            };
            PlayFabClientAPI.UpdateUserData(request,
                result => Debug.Log("[CASS] PlayFab grant key cleared: " + key),
                error => Debug.LogWarning("[CASS] PlayFab grant key clear failed: " + key + " " +
                                          (error != null ? error.GenerateErrorReport() : "unknown error")));
        }

        // Reads level/xp/cash out of PlayFab user data. Returns false when no usable
        // progress record exists (new account) so the caller uploads the local save.
        public static bool TryParseCloudProgress(Dictionary<string, UserDataRecord> data,
            out int level, out float xp, out int cash)
        {
            level = 1;
            xp = 0f;
            cash = 0;
            if (data == null || data.Count == 0) return false;

            bool any = false;
            UserDataRecord rec;

            if (data.TryGetValue(CloudLevelKey, out rec) && rec != null && !string.IsNullOrEmpty(rec.Value))
            {
                int parsed;
                if (int.TryParse(rec.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                {
                    level = Mathf.Max(1, parsed);
                    any = true;
                }
            }

            if (data.TryGetValue(CloudXpKey, out rec) && rec != null && !string.IsNullOrEmpty(rec.Value))
            {
                float parsed;
                if (float.TryParse(rec.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) &&
                    !float.IsNaN(parsed) && !float.IsInfinity(parsed) && parsed >= 0f)
                {
                    xp = parsed;
                    any = true;
                }
            }

            if (data.TryGetValue(CloudCashKey, out rec) && rec != null && !string.IsNullOrEmpty(rec.Value))
            {
                int parsed;
                if (int.TryParse(rec.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                {
                    cash = Mathf.Max(0, parsed);
                    any = true;
                }
            }

            return any;
        }

        // Queues a cloud save of cash/level/xp to the logged-in player's PlayFab account.
        // While a request is in flight the newest values are held and sent on completion.
        public bool SaveProgress(int cash, int level, float xp)
        {
            if (!IsPlayFabLoggedIn || !AutoConnectEnabled) return false;
            if (saveInFlight)
            {
                savePending = true;
                pendingCash = cash;
                pendingLevel = level;
                pendingXp = xp;
                return true;
            }
            SendCloudSave(cash, level, xp);
            return true;
        }

        // Builds the user-data payload for one progress save. Kept separate from the
        // API call so the smoke test can assert every key without a live account.
        public static Dictionary<string, string> BuildCloudSaveData(int cash, int level, float xp)
        {
            return new Dictionary<string, string>
            {
                { CloudCashKey, Mathf.Max(0, cash).ToString(CultureInfo.InvariantCulture) },
                { CloudLevelKey, Mathf.Max(1, level).ToString(CultureInfo.InvariantCulture) },
                { CloudXpKey, Mathf.Max(0f, xp).ToString("R", CultureInfo.InvariantCulture) },
                { CloudUpgradesKey, ScooterUpgrades.ExportOwnedCsv() },
                { CloudUpgradeEquipKey, ScooterUpgrades.ExportEquippedCsv() },
                { CloudCashMirrorKey, Mathf.Max(0, PlayerPrefs.GetInt(CashMirrorPrefKey, 0)).ToString(CultureInfo.InvariantCulture) },
                { CloudCosmeticsKey, Cosmetics.ExportOwnedCsv() },
                { CloudCosmeticEquipKey, Cosmetics.ExportEquipped() },
                { CloudQuestsKey, Quests.ExportStateJson() }
            };
        }

        void SendCloudSave(int cash, int level, float xp)
        {
            saveInFlight = true;
            UpdateUserDataRequest request = new UpdateUserDataRequest
            {
                Data = BuildCloudSaveData(cash, level, xp),
                Permission = UserDataPermission.Public
            };
            PlayFabClientAPI.UpdateUserData(request, OnCloudSaveSuccess, OnCloudSaveError);
        }

        void OnCloudSaveSuccess(UpdateUserDataResult result)
        {
            saveInFlight = false;
            CloudSaveSuccesses++;
            CloudStatus = "SYNCED";
            CloudSaveCompleted?.Invoke(true);
            if (savePending)
            {
                savePending = false;
                SendCloudSave(pendingCash, pendingLevel, pendingXp);
            }
            RaiseState();
        }

        void OnCloudSaveError(PlayFabError error)
        {
            saveInFlight = false;
            CloudSaveFailures++;
            CloudStatus = "SAVE FAILED";
            Debug.LogWarning("[CASS] PlayFab cloud save failed: " + (error != null ? error.GenerateErrorReport() : "unknown error"));
            CloudSaveCompleted?.Invoke(false);
            if (savePending)
            {
                savePending = false;
                SendCloudSave(pendingCash, pendingLevel, pendingXp);
            }
            RaiseState();
        }

        // ---------------- PlayFab virtual currency (CASH) ----------------

        // Keeps the PlayFab CASH balance level with the local wallet. PlayFab only
        // lets a client add or subtract, so the device stores the balance it last
        // pushed and sends the difference on every save.
        public bool SyncCash(int cash)
        {
            if (!IsPlayFabLoggedIn || !AutoConnectEnabled || cashCurrencyMissing || legacyEconomyBlocked) return false;
            int target = Mathf.Max(0, cash);
            if (cashInFlight || purchasesInFlight > 0)
            {
                cashPending = true;
                pendingCashSync = target;
                return true;
            }

            int mirror = PlayerPrefs.GetInt(CashMirrorPrefKey, 0);
            int delta = target - mirror;
            if (delta == 0) return false;

            cashInFlight = true;
            cashInFlightValue = target;
            CashSyncPushes++;
            CashSyncStatus = "SYNCING";
            if (delta > 0)
            {
                AddUserVirtualCurrencyRequest request = new AddUserVirtualCurrencyRequest
                {
                    Amount = delta,
                    VirtualCurrency = CashCurrencyCode
                };
                PlayFabClientAPI.AddUserVirtualCurrency(request, OnCashSyncSuccess, OnCashSyncError);
            }
            else
            {
                SubtractUserVirtualCurrencyRequest request = new SubtractUserVirtualCurrencyRequest
                {
                    Amount = -delta,
                    VirtualCurrency = CashCurrencyCode
                };
                PlayFabClientAPI.SubtractUserVirtualCurrency(request, OnCashSyncSuccess, OnCashSyncError);
            }
            return true;
        }

        void OnCashSyncSuccess(ModifyUserVirtualCurrencyResult result)
        {
            cashInFlight = false;
            int balance = result != null ? result.Balance : cashInFlightValue;
            SetCashMirror(balance);
            LastCashSynced = cashInFlightValue;
            CashSyncStatus = "CURRENCY SYNCED";
            Debug.Log("[CASS] PlayFab " + CashCurrencyCode + " synced balance=" + balance);
            // Mirror the new balance up to user data now, so a second device (or a
            // reinstall) computes its next delta from the currency balance PlayFab
            // actually holds instead of double-counting this one.
            if (IsPlayFabLoggedIn)
            {
                UpdateUserDataRequest mirrorRequest = new UpdateUserDataRequest
                {
                    Data = new Dictionary<string, string>
                    {
                        { CloudCashMirrorKey, Mathf.Max(0, balance).ToString(CultureInfo.InvariantCulture) }
                    },
                    Permission = UserDataPermission.Public
                };
                PlayFabClientAPI.UpdateUserData(mirrorRequest, OnCashMirrorSaved, OnCashMirrorSaveError);
            }
            if (cashPending)
            {
                cashPending = false;
                SyncCash(pendingCashSync);
            }
            RaiseState();
        }

        void OnCashMirrorSaved(UpdateUserDataResult result)
        {
        }

        void OnCashMirrorSaveError(PlayFabError error)
        {
            Debug.LogWarning("[CASS] PlayFab cash mirror save failed: " +
                             (error != null ? error.GenerateErrorReport() : "unknown error"));
        }

        void OnCashSyncError(PlayFabError error)
        {
            cashInFlight = false;
            CashSyncFailures++;
            if (IsLegacyEconomyDisabled(error))
            {
                MarkLegacyEconomyBlocked();
                cashPending = false;
                RaiseState();
                return;
            }
            bool missing = error != null &&
                (error.Error == PlayFabErrorCode.InvalidVirtualCurrency ||
                 error.Error == PlayFabErrorCode.InvalidCurrencyCode ||
                 error.Error == PlayFabErrorCode.InvalidVirtualCurrencyCode);
            if (missing)
            {
                cashCurrencyMissing = true;
                CashSyncStatus = "CURRENCY MISSING";
                AddSystemLine("PLAYFAB CURRENCY " + CashCurrencyCode +
                              " NOT FOUND - CREATE IT IN GAME MANAGER > ECONOMY > CURRENCY");
            }
            else
            {
                CashSyncStatus = "CURRENCY SAVE FAILED";
            }
            Debug.LogWarning("[CASS] PlayFab " + CashCurrencyCode + " sync failed: " +
                             (error != null ? error.GenerateErrorReport() : "unknown error"));
            if (cashPending)
            {
                cashPending = false;
                SyncCash(pendingCashSync);
            }
            RaiseState();
        }

        void SetCashMirror(int value)
        {
            PlayerPrefs.SetInt(CashMirrorPrefKey, Mathf.Max(0, value));
            PlayerPrefs.Save();
        }

        static bool IsLegacyEconomyDisabled(PlayFabError error)
        {
            return error != null && error.Error == PlayFabErrorCode.ProductDisabledForTitle;
        }

        // PlayFab Evaluation Mode titles reject legacy economy calls (currency,
        // inventory, purchase) with ProductDisabledForTitle. Progress, grants and
        // owned cosmetics keep syncing through User Data; stop hammering the API.
        void MarkLegacyEconomyBlocked()
        {
            if (legacyEconomyBlocked) return;
            legacyEconomyBlocked = true;
            cashCurrencyMissing = false;
            CashSyncStatus = "CLOUD DATA MODE";
            LastPurchaseStatus = "CLOUD DATA MODE";
            Debug.Log("[CASS] PlayFab legacy economy disabled for title - cash/purchases sync via User Data.");
        }

        // ---------------- PlayFab balance + inventory reads ----------------

        // The client GetUserInventory result carries both the player's inventory and
        // every virtual-currency balance, so one round-trip reads the CS balance and
        // unlocks any granted cosmetics.
        public void RequestInventory()
        {
            if (!IsPlayFabLoggedIn || legacyEconomyBlocked) return;
            PlayFabClientAPI.GetUserInventory(new GetUserInventoryRequest(), OnInventoryLoaded, OnInventoryError);
        }

        void OnInventoryLoaded(GetUserInventoryResult result)
        {
            if (result == null) return;
            int grants = 0;
            if (result.Inventory != null)
            {
                for (int i = 0; i < result.Inventory.Count; i++)
                {
                    ItemInstance item = result.Inventory[i];
                    if (item == null || string.IsNullOrEmpty(item.ItemId)) continue;
                    if (Cosmetics.Find(item.ItemId) == null) continue;
                    if (Cosmetics.Grant(item.ItemId)) grants++;
                }
            }
            if (grants > 0)
            {
                InventoryGrants += grants;
                Debug.Log("[CASS] PlayFab inventory unlocked " + grants + " cosmetic(s).");
            }
            int balance;
            if (result.VirtualCurrency != null)
            {
                CurrencyBalanceReads++;
                if (result.VirtualCurrency.TryGetValue(CashCurrencyCode, out balance))
                {
                    LastCashBalance = balance;
                    cashCurrencyMissing = false;
                    CashSyncStatus = CashCurrencyCode + " BALANCE " + balance;
                    Debug.Log("[CASS] PlayFab " + CashCurrencyCode + " balance=" + balance);
                    CloudCashBalanceReceived?.Invoke(balance);
                }
                else
                {
                    // No CS entry yet: the currency either has zero grants or was never
                    // created. The next SyncCash call reports which one it is.
                    CashSyncStatus = CashCurrencyCode + " NO BALANCE YET";
                }
            }
            if (grants > 0) RaiseState();
        }

        void OnInventoryError(PlayFabError error)
        {
            if (IsLegacyEconomyDisabled(error))
            {
                MarkLegacyEconomyBlocked();
                RaiseState();
                return;
            }
            Debug.LogWarning("[CASS] PlayFab inventory read failed: " +
                             (error != null ? error.GenerateErrorReport() : "unknown error"));
        }

        // ---------------- PlayFab cosmetic purchases ----------------

        // Buys a cosmetic from the legacy catalog so PlayFab writes a permanent
        // ItemInstance into the player's inventory. The local wallet has already
        // paid at this point: the mirror is moved down by the same price so the
        // next inventory read does not subtract it from the wallet a second time.
        public bool PurchaseCosmetic(string itemId, int price)
        {
            if (!IsPlayFabLoggedIn || legacyEconomyBlocked || string.IsNullOrEmpty(itemId) || price < 0)
                return false;
            PurchaseItemRequest request = new PurchaseItemRequest
            {
                CatalogVersion = CosmeticsCatalogVersion,
                ItemId = itemId,
                Price = price,
                VirtualCurrency = CashCurrencyCode
            };
            LastPurchaseStatus = "BUYING " + itemId;
            purchasesInFlight++;
            Debug.Log("[CASS] PlayFab purchase request item=" + itemId + " price=" + price + " " + CashCurrencyCode);
            PlayFabClientAPI.PurchaseItem(request,
                result => OnPurchaseItemSuccess(itemId, price, result),
                error => OnPurchaseItemError(itemId, error));
            return true;
        }

        void FinishPurchase()
        {
            if (purchasesInFlight > 0) purchasesInFlight--;
            if (purchasesInFlight == 0 && cashPending)
            {
                int target = pendingCashSync;
                cashPending = false;
                SyncCash(target);
            }
        }

        void OnPurchaseItemSuccess(string itemId, int price, PurchaseItemResult result)
        {
            PurchasesSynced++;
            int mirror = PlayerPrefs.GetInt(CashMirrorPrefKey, 0);
            SetCashMirror(Mathf.Max(0, mirror - Mathf.Max(0, price)));
            int items = result != null && result.Items != null ? result.Items.Count : 0;
            LastPurchaseStatus = "BOUGHT " + itemId;
            CashSyncStatus = CashCurrencyCode + " BOUGHT " + itemId;
            Debug.Log("[CASS] PlayFab purchased " + itemId + " for " + price + " " + CashCurrencyCode +
                      " instance(s)=" + items);
            // Refresh the inventory so the new ItemInstance and the post-purchase
            // CS balance are read back without touching the wallet.
            FinishPurchase();
            RequestInventory();
            RaiseState();
        }

        void OnPurchaseItemError(string itemId, PlayFabError error)
        {
            PurchaseFailures++;
            if (IsLegacyEconomyDisabled(error))
            {
                MarkLegacyEconomyBlocked();
                LastPurchaseStatus = "SAVED TO USER DATA " + itemId;
                FinishPurchase();
                RaiseState();
                return;
            }
            LastPurchaseStatus = "BUY FAILED " + itemId;
            CashSyncStatus = "PURCHASE FAILED";
            string detail = error != null
                ? (string.IsNullOrEmpty(error.ErrorMessage) ? error.Error.ToString() : error.ErrorMessage)
                : "unknown error";
            Debug.LogWarning("[CASS] PlayFab purchase failed item=" + itemId + ": " +
                             (error != null ? error.GenerateErrorReport() : "unknown error"));
            AddSystemLine("PLAYFAB PURCHASE FAILED - " + itemId + " (" + detail + ")");
            FinishPurchase();
            RaiseState();
        }

        void ConnectPhoton()
        {
            if (!OnlineEnabled) return;
            if (PhotonNetwork.InRoom) return;
            ClientState state = PhotonNetwork.NetworkClientState;
            // A fresh PhotonNetwork starts in PeerCreated (not Disconnected) until
            // the first ConnectUsingSettings call; both states are connectable.
            if (state != ClientState.Disconnected && state != ClientState.PeerCreated)
            {
                connecting = state != ClientState.ConnectedToMasterServer && state != ClientState.JoinedLobby;
                return;
            }

            if (string.IsNullOrEmpty(PhotonNetwork.NickName)) PhotonNetwork.NickName = LocalPlayerName;

            // WebGL has no raw UDP socket: dial wss:// (port 443) directly instead of
            // handing the browser a UDP protocol and waiting for the fallback.
            ConnectionProtocol protocol = ConnectionProtocol.Udp;
            bool webgl = false;
#if UNITY_WEBGL && !UNITY_EDITOR
            webgl = true;
            protocol = ConnectionProtocol.WebSocketSecure;
#endif
            AppSettings app = new AppSettings
            {
                AppIdRealtime = photonAppId.Trim(),
                AppIdVoice = photonAppId.Trim(),
                AppVersion = string.IsNullOrEmpty(appVersion) ? "1.0" : appVersion,
                UseNameServer = true,
                FixedRegion = "",
                Protocol = protocol,
                EnableProtocolFallback = !webgl,
                NetworkLogging = DebugLevel.ERROR,
                AuthMode = AuthModeOption.Auth
            };

            if (PhotonNetwork.PhotonServerSettings != null)
            {
                PhotonNetwork.PhotonServerSettings.AppSettings = app;
                PhotonNetwork.PhotonServerSettings.StartInOfflineMode = false;
            }
            // Keep the Photon receive pump alive while the tab is hidden; without it a
            // backgrounded browser tab misses pings and gets disconnected by the server.
            PhotonNetwork.KeepAliveInBackground = 60f;

            connecting = true;
            SetStatus("CONNECTING TO PHOTON...");
            bool ok = PhotonNetwork.ConnectUsingSettings(app);
            if (!ok)
            {
                connecting = false;
                SetStatus("PHOTON CONNECT FAILED");
            }
        }

        // Dial again after a drop. Backs off 1.5s -> 10s and remembers the room that
        // was joined so the player lands back with the same crew.
        void TickReconnect()
        {
            if (!reconnectPending) return;
            if (!AutoConnectEnabled || !autoConnect || !OnlineEnabled) return;
            if (PhotonNetwork.InRoom) { reconnectPending = false; return; }
            ClientState state = PhotonNetwork.NetworkClientState;
            if (state != ClientState.Disconnected && state != ClientState.PeerCreated) return;
            reconnectTimer -= Time.unscaledDeltaTime;
            if (reconnectTimer > 0f) return;
            reconnectAttempts++;
            reconnectTimer = Mathf.Min(10f, 1.5f * reconnectAttempts);
            rejoinOnMaster = !string.IsNullOrEmpty(lastRoom);
            Debug.Log("[CASS] Photon auto-reconnect attempt " + reconnectAttempts +
                      (rejoinOnMaster ? " -> " + lastRoom : ""));
            ConnectPhoton();
        }

        // ---------------- Photon callbacks ----------------

        public void OnConnected()
        {
            connecting = true;
        }

        public void OnConnectedToMaster()
        {
            connecting = false;
            Debug.Log("[CASS] Photon connected to master.");
            if (!PhotonNetwork.InRoom) SetStatus("ONLINE - CHOOSE A ROOM");
            if (rejoinOnMaster && !string.IsNullOrEmpty(lastRoom) && !PhotonNetwork.InRoom)
            {
                rejoinOnMaster = false;
                pendingRoom = lastRoom;
                pendingRandom = false;
            }
            ExecutePending();
        }

        public void OnDisconnected(DisconnectCause cause)
        {
            connecting = false;
            pendingRandom = false;
            Debug.LogWarning("[CASS] Photon disconnected: " + cause);
            SetStatus("DISCONNECTED (" + cause + ") - RECONNECTING");
            // Retry unless we are shutting down or never wanted a connection at all.
            if (AutoConnectEnabled && autoConnect && OnlineEnabled)
            {
                reconnectPending = true;
                reconnectAttempts = 0;
                reconnectTimer = 1.5f;
            }
        }

        void RegisterCallbacks()
        {
            if (callbacksRegistered) return;
            PhotonNetwork.AddCallbackTarget(this);
            callbacksRegistered = true;
        }

        void UnregisterCallbacks()
        {
            if (!callbacksRegistered) return;
            PhotonNetwork.RemoveCallbackTarget(this);
            callbacksRegistered = false;
        }

        // ---------------- rooms ----------------

        public static string NormalizeRoomName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim().ToUpperInvariant();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            bool lastSpace = false;
            for (int i = 0; i < s.Length && sb.Length < MaxRoomNameLength; i++)
            {
                char c = s[i];
                bool letter = c >= 'A' && c <= 'Z';
                bool digit = c >= '0' && c <= '9';
                bool allowedPunct = c == '-' || c == '_';
                if (letter || digit || allowedPunct)
                {
                    sb.Append(c);
                    lastSpace = false;
                }
                else if (char.IsWhiteSpace(c))
                {
                    if (sb.Length > 0 && !lastSpace)
                    {
                        sb.Append(' ');
                        lastSpace = true;
                    }
                }
            }
            return sb.ToString().Trim();
        }

        public static string GenerateRoomCode()
        {
            char[] code = new char[RoomCodeLength];
            for (int i = 0; i < RoomCodeLength; i++)
                code[i] = CodeChars[UnityEngine.Random.Range(0, CodeChars.Length)];
            return new string(code);
        }

        public bool JoinCustomRoom(string rawName)
        {
            string code = NormalizeRoomName(rawName);
            if (string.IsNullOrEmpty(code))
            {
                SetStatus("TYPE A ROOM NAME FIRST");
                return false;
            }
            if (!OnlineEnabled)
            {
                SetStatus("OFFLINE - ADD PHOTON APP ID IN CassNetwork");
                AddSystemLine("ROOM UNAVAILABLE - OFFLINE (PLACEHOLDER IDS)");
                return false;
            }

            pendingRoom = code;
            pendingRandom = false;
            randomCreateRetries = 0;

            if (PhotonNetwork.InRoom)
            {
                if (RoomCode == code)
                {
                    pendingRoom = null;
                    SetStatus("ALREADY IN ROOM " + code);
                    return true;
                }
                SetStatus("SWITCHING TO " + code + "...");
                PhotonNetwork.LeaveRoom();
                return true;
            }

            ClientState state = PhotonNetwork.NetworkClientState;
            if (state == ClientState.ConnectedToMasterServer || state == ClientState.JoinedLobby)
                ExecutePending();
            else
            {
                SetStatus("CONNECTING...");
                ConnectPhoton();
            }
            return true;
        }

        public bool JoinRandomRoom()
        {
            if (!OnlineEnabled)
            {
                SetStatus("OFFLINE - ADD PHOTON APP ID IN CassNetwork");
                AddSystemLine("RANDOM ROOM UNAVAILABLE - OFFLINE (PLACEHOLDER IDS)");
                return false;
            }

            pendingRandom = true;
            pendingRoom = null;
            randomCreateRetries = 0;

            if (PhotonNetwork.InRoom)
            {
                SetStatus("FINDING RANDOM ROOM...");
                PhotonNetwork.LeaveRoom();
                return true;
            }

            ClientState state = PhotonNetwork.NetworkClientState;
            if (state == ClientState.ConnectedToMasterServer || state == ClientState.JoinedLobby)
                ExecutePending();
            else
            {
                SetStatus("CONNECTING...");
                ConnectPhoton();
            }
            return true;
        }

        public void LeaveRoom()
        {
            pendingRoom = null;
            pendingRandom = false;
            if (PhotonNetwork.InRoom)
            {
                SetStatus("LEAVING ROOM...");
                PhotonNetwork.LeaveRoom();
            }
            else if (!OnlineEnabled)
            {
                SetStatus("OFFLINE - FILL PHOTON APP ID + PLAYFAB TITLE ID");
            }
            else
            {
                SetStatus("NOT IN A ROOM");
            }
        }

        void ExecutePending()
        {
            if (!OnlineEnabled) return;
            if (PhotonNetwork.NetworkClientState != ClientState.ConnectedToMasterServer &&
                PhotonNetwork.NetworkClientState != ClientState.JoinedLobby)
                return;

            if (!string.IsNullOrEmpty(pendingRoom))
            {
                string code = pendingRoom;
                pendingRoom = null;
                StartJoinOrCreate(code);
                return;
            }
            if (pendingRandom)
            {
                pendingRandom = false;
                StartRandomJoin();
            }
        }

        void StartJoinOrCreate(string code)
        {
            SetStatus("JOINING " + code + "...");
            RoomOptions options = BuildRoomOptions(code);
            if (!PhotonNetwork.JoinOrCreateRoom(code, options, TypedLobby.Default))
                SetStatus("JOIN FAILED - RETRY");
            RaiseState();
        }

        RoomOptions BuildRoomOptions(string code)
        {
            bool randomPool = code.Length == RoomCodeLength;
            int maxPlayers = Mathf.Clamp(maxPlayersPerRoom, 2, 20);
            return new RoomOptions
            {
                MaxPlayers = maxPlayers,
                IsVisible = true,
                IsOpen = true,
                PublishUserId = true,
                PlayerTtl = 0,
                EmptyRoomTtl = 0,
                CustomRoomProperties = new Hashtable { { RandomRoomProperty, randomPool ? 1 : 0 } },
                CustomRoomPropertiesForLobby = new[] { RandomRoomProperty }
            };
        }

        void StartRandomJoin()
        {
            if (PhotonNetwork.InRoom) return;
            SetStatus("FINDING RANDOM ROOM...");
            RaiseState();
            Hashtable expected = new Hashtable { { RandomRoomProperty, 1 } };
            if (!PhotonNetwork.JoinRandomRoom(expected, 0))
                CreateRandomCodeRoom();
        }

        void CreateRandomCodeRoom()
        {
            if (PhotonNetwork.InRoom) return;
            string code = GenerateRoomCode();
            SetStatus("OPENING RANDOM ROOM " + code + "...");
            RoomOptions options = BuildRoomOptions(code);
            if (!PhotonNetwork.JoinOrCreateRoom(code, options, TypedLobby.Default))
                SetStatus("RANDOM ROOM FAILED - RETRY");
            RaiseState();
        }

        // ---------------- chat ----------------

        public bool SendChat(string raw)
        {
            string message = raw != null ? raw.Trim() : "";
            if (message.Length == 0) return false;
            if (message.Length > MaxChatLength) message = message.Substring(0, MaxChatLength);

            AddChatLine(LocalPlayerName + ": " + message);

            if (!OnlineEnabled)
            {
                AddSystemLine("OFFLINE - MESSAGE NOT SENT");
                return true;
            }
            if (!PhotonNetwork.InRoom)
            {
                AddSystemLine("NOT IN A ROOM - MESSAGE NOT SENT");
                return true;
            }

            Hashtable payload = new Hashtable
            {
                { "s", LocalPlayerName },
                { "m", message }
            };
            RaiseEventOptions options = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
            PhotonNetwork.RaiseEvent(ChatEventCode, payload, options, SendOptions.SendReliable);
            return true;
        }

        void AddChatLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            ChatLog.Add(line);
            while (ChatLog.Count > MaxChatLog) ChatLog.RemoveAt(0);
            if (ChatLineAdded != null) ChatLineAdded(line);
        }

        void AddSystemLine(string line)
        {
            AddChatLine("-- " + line);
        }

        // ---------------- voice ----------------

        public void ToggleVoiceMute()
        {
            SetVoiceMuted(!VoiceMuted);
        }

        public void SetVoiceMuted(bool muted)
        {
            VoiceMuted = muted;
            if (voiceRecorder != null) voiceRecorder.TransmitEnabled = !muted;
            if (voiceClient != null && voiceClient.PrimaryRecorder != null && voiceClient.PrimaryRecorder != voiceRecorder)
                voiceClient.PrimaryRecorder.TransmitEnabled = !muted;
            RaiseState();
        }

        // ---------------- presentation helpers ----------------

        public string BuildPlayerListText()
        {
            if (!PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom == null)
                return "NOT IN A ROOM";
            Photon.Realtime.Player[] players = PhotonNetwork.PlayerList;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append("PLAYERS IN ROOM (").Append(players.Length).Append("/").Append(PhotonNetwork.CurrentRoom.MaxPlayers).Append(")");
            for (int i = 0; i < players.Length; i++)
            {
                Photon.Realtime.Player p = players[i];
                if (p == null) continue;
                string nick = string.IsNullOrEmpty(p.NickName) ? ("PLAYER" + p.ActorNumber) : p.NickName;
                bool you = PhotonNetwork.LocalPlayer != null && p.ActorNumber == PhotonNetwork.LocalPlayer.ActorNumber;
                sb.Append("\n").Append(you ? "> " : "  ").Append(nick);
                if (you) sb.Append("  (YOU)");
                if (p.IsMasterClient) sb.Append("  [HOST]");
            }
            return sb.ToString();
        }

        void SetStatus(string status)
        {
            Status = status;
            RaiseState();
        }

        void RaiseState()
        {
            if (StateChanged != null) StateChanged();
        }

        public void OnRegionListReceived(RegionHandler regionHandler) { }
        public void OnCustomAuthenticationResponse(Dictionary<string, object> data) { }
        public void OnCustomAuthenticationFailed(string debugMessage)
        {
            SetStatus("PHOTON AUTH FAILED");
        }

        public void OnFriendListUpdate(List<Photon.Realtime.FriendInfo> friendList) { }
        public void OnCreatedRoom() { }

        public void OnCreateRoomFailed(short returnCode, string message)
        {
            SetStatus("CREATE ROOM FAILED: " + message);
        }

        public void OnJoinedRoom()
        {
            connecting = false;
            SelfKickedByOwner = false;
            AttachVoiceRecorder();
            PublishLocalIdentity();
            RemotePlayers.Clear();
            RemoteScooters.Clear();
            mutedActorNumbers.Clear();
            explicitMutedActors.Clear();
            positionSendTimer = 0f;
            pruneTimer = 0f;

            // A ban persisted by any client that received the owner's ban event is
            // re-checked here so a banned PlayFab id never stays in a room.
            string ownPf = !string.IsNullOrEmpty(PlayFabId) ? PlayFabId : PlayerPrefs.GetString(PlayFabIdPrefKey, "");
            if (IsBannedPlayFabId(ownPf))
            {
                SetStatus("BANNED");
                AddSystemLine("YOU ARE BANNED FROM ROOMS");
                if (PhotonNetwork.InRoom) PhotonNetwork.LeaveRoom();
                return;
            }

            string code = RoomCode;
            lastRoom = code;
            reconnectPending = false;
            reconnectAttempts = 0;
            Debug.Log("[CASS] Photon joined room " + code + ".");
            SetStatus("IN ROOM " + code);
            AddSystemLine("JOINED ROOM " + code);
            ApplyVoiceMutes();
        }

        public void OnJoinRoomFailed(short returnCode, string message)
        {
            if (pendingRandom && randomCreateRetries < 3)
            {
                randomCreateRetries++;
                CreateRandomCodeRoom();
                return;
            }
            SetStatus("JOIN FAILED: " + message);
        }

        public void OnJoinRandomFailed(short returnCode, string message)
        {
            CreateRandomCodeRoom();
        }

        public void OnLeftRoom()
        {
            RemotePlayers.Clear();
            RemoteScooters.Clear();
            mutedActorNumbers.Clear();
            explicitMutedActors.Clear();
            AddSystemLine("LEFT ROOM");
            if (pendingRoom != null || pendingRandom)
            {
                SetStatus("CHOOSING ROOM...");
                ExecutePending();
            }
            else
            {
                lastRoom = "";
                SetStatus("ONLINE - CHOOSE A ROOM");
            }
        }

        public void OnPlayerEnteredRoom(Photon.Realtime.Player newPlayer)
        {
            string nick = newPlayer != null ? newPlayer.NickName : "PLAYER";
            string newPf = GetPlayerPlayFabId(newPlayer);
            if (newPlayer != null && PhotonNetwork.IsMasterClient && IsBannedPlayFabId(newPf))
            {
                AddSystemLine(nick + " IS BANNED - REMOVED");
                PhotonNetwork.CloseConnection(newPlayer);
                RaiseState();
                return;
            }
            AddSystemLine(nick + " JOINED THE ROOM");
            RaiseState();
        }

        public void OnPlayerLeftRoom(Photon.Realtime.Player otherPlayer)
        {
            if (otherPlayer != null) RemoveRemotePlayer(otherPlayer.ActorNumber);
            string nick = otherPlayer != null ? otherPlayer.NickName : "PLAYER";
            AddSystemLine(nick + " LEFT THE ROOM");
            RaiseState();
        }

        public void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged) { RaiseState(); }
        public void OnPlayerPropertiesUpdate(Photon.Realtime.Player targetPlayer, Hashtable changedProps)
        {
            if (targetPlayer != null)
            {
                if (mutedPlayFabIds.Count > 0 || mutedActorNumbers.Count > 0 || explicitMutedActors.Count > 0)
                    ApplyVoiceMutes();
                string pf = GetPlayerPlayFabId(targetPlayer);
                if (!targetPlayer.IsLocal && PhotonNetwork.IsMasterClient && IsBannedPlayFabId(pf))
                {
                    string nick = string.IsNullOrEmpty(targetPlayer.NickName) ? "PLAYER" + targetPlayer.ActorNumber : targetPlayer.NickName;
                    AddSystemLine(nick + " IS BANNED - REMOVED");
                    PhotonNetwork.CloseConnection(targetPlayer);
                }
            }
            RaiseState();
        }
        public void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient) { RaiseState(); }

        public void OnEvent(EventData photonEvent)
        {
            if (photonEvent == null) return;
            if (photonEvent.Code == PositionEventCode)
            {
                HandlePositionEvent(photonEvent.Sender, photonEvent.CustomData as IDictionary);
                return;
            }
            if (photonEvent.Code == ScooterEventCode)
            {
                HandleScooterEvent(photonEvent.Sender, photonEvent.CustomData);
                return;
            }
            if (photonEvent.Code == OwnerEventCode)
            {
                Photon.Realtime.Player senderPlayer = PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null
                    ? PhotonNetwork.CurrentRoom.GetPlayer(photonEvent.Sender, false) : null;
                // The sender's PlayFab id comes ONLY from their Photon custom
                // properties, never from fields inside the payload.
                HandleOwnerActionFrom(GetPlayerPlayFabId(senderPlayer), photonEvent.CustomData as IDictionary);
                return;
            }
            if (photonEvent.Code != ChatEventCode) return;
            if (PhotonNetwork.LocalPlayer != null && photonEvent.Sender == PhotonNetwork.LocalPlayer.ActorNumber) return;
            if (IsActorMuted(photonEvent.Sender)) return;

            IDictionary data = photonEvent.CustomData as IDictionary;
            if (data == null || !data.Contains("s") || !data.Contains("m")) return;
            string sender = data["s"] as string;
            string message = data["m"] as string;
            if (string.IsNullOrEmpty(sender)) sender = "PLAYER";
            if (string.IsNullOrEmpty(message)) return;
            AddChatLine(sender + ": " + message);
        }

        // ---------------- owner actions + moderation ----------------

        public bool IsOwnerPlayFabId(string pf)
        {
            return !string.IsNullOrEmpty(pf) && string.Equals(pf, OwnerPlayFabId, StringComparison.Ordinal);
        }

        public string GetPlayerPlayFabId(Photon.Realtime.Player player)
        {
            if (player == null) return "";
            Hashtable props = player.CustomProperties;
            if (props == null || !props.ContainsKey(PlayerPlayFabIdPropKey)) return "";
            return (props[PlayerPlayFabIdPropKey] as string) ?? "";
        }

        // Pushes this client's PlayFab id + owner flag onto the Photon player so
        // room members can target grants and receiver checks read sender identity
        // from the published player property, never from an event payload.
        public void PublishLocalIdentity()
        {
            if (!PhotonNetwork.InRoom || PhotonNetwork.LocalPlayer == null) return;
            string pf = !string.IsNullOrEmpty(PlayFabId) ? PlayFabId : PlayerPrefs.GetString(PlayFabIdPrefKey, "");
            bool owner = IsOwner;
            string build = ScooterUpgrades.ExportEquippedCsv();
            Hashtable current = PhotonNetwork.LocalPlayer.CustomProperties;
            if (current != null && current.ContainsKey(PlayerPlayFabIdPropKey) && current.ContainsKey(PlayerOwnerPropKey))
            {
                string curPf = (current[PlayerPlayFabIdPropKey] as string) ?? "";
                object rawOwner = current[PlayerOwnerPropKey];
                bool curOwner = rawOwner is bool && (bool)rawOwner;
                string curBuild = current.ContainsKey(PlayerUpgradePropKey) ? (current[PlayerUpgradePropKey] as string) ?? "" : "";
                if (curPf == pf && curOwner == owner && curBuild == build) return;
            }
            Hashtable props = new Hashtable(3);
            props[PlayerPlayFabIdPropKey] = pf;
            props[PlayerOwnerPropKey] = owner;
            props[PlayerUpgradePropKey] = build;
            PhotonNetwork.LocalPlayer.SetCustomProperties(props);
        }

        static void ParseModerationList(string raw, HashSet<string> target)
        {
            if (string.IsNullOrEmpty(raw)) return;
            string[] parts = raw.Split(new[] { ',', ';', '|', ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string id = parts[i].Trim();
                if (id.Length > 0) target.Add(id);
            }
        }

        static string JoinModerationList(HashSet<string> source)
        {
            List<string> ids = new List<string>(source);
            ids.Sort(StringComparer.Ordinal);
            return string.Join(",", ids.ToArray());
        }

        public void LoadModerationLists()
        {
            bannedPlayFabIds.Clear();
            mutedPlayFabIds.Clear();
            ParseModerationList(PlayerPrefs.GetString(BanListPrefKey, ""), bannedPlayFabIds);
            ParseModerationList(PlayerPrefs.GetString(MuteListPrefKey, ""), mutedPlayFabIds);
        }

        public void SaveModerationLists()
        {
            PlayerPrefs.SetString(BanListPrefKey, JoinModerationList(bannedPlayFabIds));
            PlayerPrefs.SetString(MuteListPrefKey, JoinModerationList(mutedPlayFabIds));
            PlayerPrefs.Save();
        }

        public bool IsBannedPlayFabId(string pf)
        {
            return !string.IsNullOrEmpty(pf) && bannedPlayFabIds.Contains(pf);
        }

        public bool IsMutedPlayFabId(string pf)
        {
            return !string.IsNullOrEmpty(pf) && mutedPlayFabIds.Contains(pf);
        }

        public bool IsActorMuted(int actorNumber)
        {
            return actorNumber > 0 && mutedActorNumbers.Contains(actorNumber);
        }

        // Rebuilds the actor-number filter from room player properties and mutes
        // the remote voice AudioSources whose stream belongs to a filtered actor.
        public void ApplyVoiceMutes()
        {
            mutedActorNumbers.Clear();
            if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null)
            {
                foreach (KeyValuePair<int, Photon.Realtime.Player> kv in PhotonNetwork.CurrentRoom.Players)
                {
                    Photon.Realtime.Player p = kv.Value;
                    if (p != null && IsMutedPlayFabId(GetPlayerPlayFabId(p))) mutedActorNumbers.Add(p.ActorNumber);
                }
            }
            foreach (int actor in explicitMutedActors)
                if (actor > 0) mutedActorNumbers.Add(actor);

            Speaker[] speakers = FindObjectsByType<Speaker>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < speakers.Length; i++)
            {
                Speaker speaker = speakers[i];
                if (speaker == null) continue;
                AudioSource source = speaker.GetComponent<AudioSource>();
                if (source == null) continue;
                bool shouldMute = speaker.RemoteVoice != null && mutedActorNumbers.Contains(speaker.RemoteVoice.PlayerId);
                if (source.mute != shouldMute) source.mute = shouldMute;
            }
        }

        static string NormalizeOwnerAction(string action)
        {
            return string.IsNullOrEmpty(action) ? "" : action.Trim().ToLowerInvariant();
        }

        bool IsValidOwnerAction(string action, string targetPf, int targetActor, string itemId, int amount)
        {
            switch (action)
            {
                case "grantcash":
                    return !string.IsNullOrEmpty(targetPf) && amount > 0;
                case "grantcosmetic":
                    return !string.IsNullOrEmpty(targetPf) && Cosmetics.Find(itemId) != null;
                case "grantpart":
                    return !string.IsNullOrEmpty(targetPf) && ScooterUpgrades.Find(itemId) != null;
                case "kick":
                case "mute":
                case "unmute":
                    return !string.IsNullOrEmpty(targetPf) || targetActor > 0;
                case "ban":
                case "unban":
                    return !string.IsNullOrEmpty(targetPf);
                default:
                    return false;
            }
        }

        // Owner-initiated action. Validates ownership and payload, relays to the
        // room, then applies the local half (self grants + moderation lists).
        public bool SendOwnerAction(string action, string targetPlayFabId, string itemId = null, int amount = 0, int targetActorNumber = 0)
        {
            if (!IsOwner) return false;
            action = NormalizeOwnerAction(action);
            string targetPf = targetPlayFabId != null ? targetPlayFabId.Trim() : "";
            itemId = itemId != null ? itemId.Trim() : "";
            if (action == "grantcash") amount = Mathf.Clamp(amount, 0, MaxOwnerCashGrant);
            if (!IsValidOwnerAction(action, targetPf, targetActorNumber, itemId, amount)) return false;

            if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null)
            {
                Hashtable payload = new Hashtable(5);
                payload["action"] = action;
                payload["target"] = targetPf;
                payload["actor"] = targetActorNumber;
                if (!string.IsNullOrEmpty(itemId)) payload["item"] = itemId;
                if (amount > 0) payload["amount"] = amount;
                PhotonNetwork.RaiseEvent(OwnerEventCode, payload, OthersOnly, SendOptions.SendReliable);
            }

            ApplyOwnerAction(action, targetPf, targetActorNumber, itemId, amount);
            return true;
        }

        // Receiver-side validation: only the exact owner PlayFab id passes.
        public void HandleOwnerActionFrom(string senderPlayFabId, IDictionary data)
        {
            if (data == null || !IsOwnerPlayFabId(senderPlayFabId))
            {
                RejectedOwnerEvents++;
                return;
            }
            string action = NormalizeOwnerAction(data.Contains("action") ? (data["action"] as string) : null);
            string targetPf = data.Contains("target") ? ((((data["target"] as string) ?? "")).Trim()) : "";
            string itemId = data.Contains("item") ? ((((data["item"] as string) ?? "")).Trim()) : "";
            int targetActor = 0;
            if (data.Contains("actor")) TryInt(data["actor"], out targetActor);
            int amount = 0;
            if (data.Contains("amount")) TryInt(data["amount"], out amount);
            if (action == "grantcash") amount = Mathf.Clamp(amount, 0, MaxOwnerCashGrant);
            if (!IsValidOwnerAction(action, targetPf, targetActor, itemId, amount))
            {
                RejectedOwnerEvents++;
                return;
            }
            ApplyOwnerAction(action, targetPf, targetActor, itemId, amount);
        }

        public void ApplyOwnerAction(string action, string targetPf, int targetActor, string itemId, int amount)
        {
            action = NormalizeOwnerAction(action);
            targetPf = targetPf != null ? targetPf.Trim() : "";
            itemId = itemId != null ? itemId.Trim() : "";
            string ownPf = !string.IsNullOrEmpty(PlayFabId) ? PlayFabId : PlayerPrefs.GetString(PlayFabIdPrefKey, "");
            bool selfTarget = (!string.IsNullOrEmpty(targetPf) && !string.IsNullOrEmpty(ownPf) &&
                               string.Equals(targetPf, ownPf, StringComparison.OrdinalIgnoreCase)) ||
                              (targetActor > 0 && PhotonNetwork.InRoom && PhotonNetwork.LocalPlayer != null &&
                               targetActor == PhotonNetwork.LocalPlayer.ActorNumber);
            string label = action + ":" + (string.IsNullOrEmpty(targetPf) ? ("#" + targetActor) : targetPf);
            if (!string.IsNullOrEmpty(itemId)) label += ":" + itemId;
            if (action == "grantcash" && amount > 0) label += ":" + amount;

            switch (action)
            {
                case "grantcash":
                    if (!selfTarget || amount <= 0) return;
                    CashGrantReceived?.Invoke(amount);
                    OwnerCashGrants++;
                    break;
                case "grantcosmetic":
                    if (!selfTarget || Cosmetics.Find(itemId) == null) return;
                    Cosmetics.Grant(itemId);
                    OwnerCosmeticGrants++;
                    PushOwnerCloudSave();
                    break;
                case "grantpart":
                    if (!selfTarget || ScooterUpgrades.Find(itemId) == null) return;
                    ScooterUpgrades.Grant(itemId);
                    OwnerPartGrants++;
                    PushOwnerCloudSave();
                    break;
                case "kick":
                    if (string.IsNullOrEmpty(targetPf) && targetActor <= 0) return;
                    ApplyOwnerKick(targetPf, targetActor, selfTarget, false);
                    break;
                case "ban":
                {
                    if (string.IsNullOrEmpty(targetPf)) return;
                    bool banAdded = bannedPlayFabIds.Add(targetPf);
                    if (banAdded) SaveModerationLists();
                    ApplyOwnerKick(targetPf, targetActor, selfTarget, true);
                    break;
                }
                case "unban":
                    if (string.IsNullOrEmpty(targetPf)) return;
                    if (bannedPlayFabIds.Remove(targetPf)) SaveModerationLists();
                    break;
                case "mute":
                {
                    if (string.IsNullOrEmpty(targetPf) && targetActor <= 0) return;
                    bool muteChanged = false;
                    if (!string.IsNullOrEmpty(targetPf) && mutedPlayFabIds.Add(targetPf)) muteChanged = true;
                    if (targetActor > 0 && explicitMutedActors.Add(targetActor)) muteChanged = true;
                    if (muteChanged) SaveModerationLists();
                    ApplyVoiceMutes();
                    break;
                }
                case "unmute":
                {
                    if (string.IsNullOrEmpty(targetPf) && targetActor <= 0) return;
                    bool unmuteChanged = false;
                    if (!string.IsNullOrEmpty(targetPf) && mutedPlayFabIds.Remove(targetPf)) unmuteChanged = true;
                    if (targetActor > 0 && explicitMutedActors.Remove(targetActor)) unmuteChanged = true;
                    if (unmuteChanged) SaveModerationLists();
                    ApplyVoiceMutes();
                    break;
                }
                default:
                    return;
            }

            OwnerActionsApplied++;
            LastOwnerAction = label;
            RaiseState();
        }

        void ApplyOwnerKick(string targetPf, int targetActor, bool selfTarget, bool banned)
        {
            string verb = banned ? "BANNED" : "KICKED";
            if (selfTarget)
            {
                SelfKickedByOwner = true;
                AddSystemLine("YOU WERE " + verb + " BY THE OWNER");
                if (PhotonNetwork.InRoom) PhotonNetwork.LeaveRoom();
                return;
            }
            if (!PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom == null) return;

            Photon.Realtime.Player target = null;
            if (targetActor > 0) target = PhotonNetwork.CurrentRoom.GetPlayer(targetActor, false);
            if (target == null && !string.IsNullOrEmpty(targetPf))
            {
                foreach (KeyValuePair<int, Photon.Realtime.Player> kv in PhotonNetwork.CurrentRoom.Players)
                {
                    Photon.Realtime.Player p = kv.Value;
                    if (p != null && string.Equals(GetPlayerPlayFabId(p), targetPf, StringComparison.OrdinalIgnoreCase))
                    {
                        target = p;
                        break;
                    }
                }
            }
            if (target != null && !target.IsLocal && PhotonNetwork.IsMasterClient)
            {
                string nick = string.IsNullOrEmpty(target.NickName) ? ("PLAYER" + target.ActorNumber) : target.NickName;
                AddSystemLine(nick + " WAS " + verb + " BY THE OWNER");
                PhotonNetwork.CloseConnection(target);
            }
        }

        // Cosmetics/parts grants touch the local inventory, so the owner (or the
        // receiving target) pushes the full cloud payload; CashLevelSystem only
        // listens to Cosmetics.Changed, not ScooterUpgrades.Changed.
        void PushOwnerCloudSave()
        {
            if (!IsPlayFabLoggedIn || !AutoConnectEnabled) return;
            CashLevelSystem eco = FindFirstObjectByType<CashLevelSystem>();
            if (eco != null) eco.PushCloud();
        }

        void HandlePositionEvent(int sender, IDictionary data)
        {
            if (data == null || sender <= 0) return;
            if (!data.Contains("x") || !data.Contains("y") || !data.Contains("z")) return;
            float x, y, z, yaw = 0f;
            if (!TryFloat(data["x"], out x) || !TryFloat(data["y"], out y) || !TryFloat(data["z"], out z)) return;
            if (data.Contains("yaw")) TryFloat(data["yaw"], out yaw);
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsNaN(z) || float.IsNaN(yaw) ||
                float.IsInfinity(x) || float.IsInfinity(y) || float.IsInfinity(z) || float.IsInfinity(yaw)) return;

            Photon.Realtime.Player p = PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null
                ? PhotonNetwork.CurrentRoom.GetPlayer(sender, false) : null;
            string nick = p != null && !string.IsNullOrEmpty(p.NickName) ? p.NickName : ("PLAYER" + sender);
            float now = Time.unscaledTime;

            for (int i = 0; i < RemotePlayers.Count; i++)
            {
                if (RemotePlayers[i].ActorNumber != sender) continue;
                RemotePlayerInfo r = RemotePlayers[i];
                r.Position = new Vector3(x, y, z);
                r.Yaw = yaw;
                r.LastSeen = now;
                if (p != null) r.NickName = nick;
                RemotePlayers[i] = r;
                return;
            }

            RemotePlayers.Add(new RemotePlayerInfo
            {
                ActorNumber = sender,
                NickName = nick,
                Position = new Vector3(x, y, z),
                Yaw = yaw,
                LastSeen = now
            });
        }

        static bool TryFloat(object raw, out float value)
        {
            value = 0f;
            if (raw == null) return false;
            if (raw is float f) { value = f; return true; }
            if (raw is double d) { value = (float)d; return true; }
            if (raw is int i) { value = i; return true; }
            try { value = Convert.ToSingle(raw); return true; }
            catch { return false; }
        }
    }
}
