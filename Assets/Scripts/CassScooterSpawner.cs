using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using UnityEngine;

namespace CassPrototype
{
    // One G4 per player, one garage.
    //
    // The bay comes from the Photon actor number, which the server hands out and
    // guarantees unique inside a room, so the allocation is authoritative and a
    // full 8 player room fills all eight bays exactly once. The local scooter is
    // warped into its own bay on spawn; every other player's scooter and rider are
    // rebuilt from the state events CassNetwork forwards, so each client sees the
    // same garage with everyone's ride parked in it.
    public class CassScooterSpawner : MonoBehaviour
    {
        [Header("SCENE WIRING")]
        public PlayerController player;
        public ScooterController scooter;
        public CassNetwork network;
        [Tooltip("Parent for the remote scooter and rider proxies. Created on demand.")]
        public Transform remoteRoot;

        [Header("SYNC")]
        public float stateSendHz = 10f;
        public float staleSeconds = 5f;

        public int LocalSlot { get; private set; }
        public int LocalActor { get; private set; }
        public bool SpawnApplied { get; private set; }
        public int RemoteCount { get { return proxies.Count; } }
        public Transform RemoteRoot { get { return remoteRoot; } }

        class Proxy
        {
            public int Slot;
            public GameObject scooterRoot;
            public GameObject riderRoot;
            public float lastSeen;
            public bool motorVisualReady;
            public bool frontMotorPair;
        }

        readonly Dictionary<int, Proxy> proxies = new Dictionary<int, Proxy>();
        readonly List<int> pruneScratch = new List<int>();
        float sendTimer;

        void Awake()
        {
            if (player == null) player = GetComponent<PlayerController>();
            if (player == null) player = Object.FindFirstObjectByType<PlayerController>();
            if (scooter == null) scooter = Object.FindFirstObjectByType<ScooterController>();
            if (network == null) network = Object.FindFirstObjectByType<CassNetwork>();

            LocalActor = PhotonNetwork.InRoom && PhotonNetwork.LocalPlayer != null
                ? PhotonNetwork.LocalPlayer.ActorNumber
                : 0;
            LocalSlot = CassSpawnLayout.SlotForActor(LocalActor);

            if (remoteRoot == null)
            {
                GameObject root = new GameObject("REMOTE_RIDERS");
                root.transform.SetParent(transform, false);
                remoteRoot = root.transform;
            }

            ApplySpawn();
        }

        // Puts the local rider and their G4 into the assigned bay. Safe to call again
        // after a room change; everything the scooter owns is reset, not just moved.
        public void ApplySpawn()
        {
            int slot = CassSpawnLayout.SlotForActor(LocalActor);
            LocalSlot = slot;

            Vector3 bay = CassSpawnLayout.GarageSlotGround(slot);
            if (scooter != null)
            {
                scooter.WarpTo(bay, CassSpawnLayout.GarageSlotYaw);
            }

            if (player != null)
            {
                Vector3 spawn = CassSpawnLayout.PlayerSpawnFor(slot);
                player.WarpTo(spawn, CassSpawnLayout.PlayerSpawnYaw);
            }

            Physics.SyncTransforms();
            SpawnApplied = scooter != null && player != null;
        }

        // Called when the room changes: a new actor number means a new bay, and the
        // proxies from the old room are gone with it.
        public void RefreshRoomIdentity()
        {
            int actor = PhotonNetwork.InRoom && PhotonNetwork.LocalPlayer != null
                ? PhotonNetwork.LocalPlayer.ActorNumber
                : 0;
            if (actor == LocalActor && SpawnApplied) return;
            LocalActor = actor;
            ClearProxies();
            ApplySpawn();
        }

        void Update()
        {
            if (network == null) return;

            if (PhotonNetwork.InRoom && PhotonNetwork.LocalPlayer != null && LocalActor != PhotonNetwork.LocalPlayer.ActorNumber)
                RefreshRoomIdentity();

            SyncFromNetwork();
            SendLocalState();
        }

        void SendLocalState()
        {
            if (network == null || scooter == null || player == null) return;
            if (!PhotonNetwork.InRoom || PhotonNetwork.LocalPlayer == null) return;

            sendTimer -= Time.unscaledDeltaTime;
            if (sendTimer > 0f) return;
            sendTimer = 1f / Mathf.Max(1f, stateSendHz);

            network.SendScooterState(
                LocalSlot,
                scooter.transform.position,
                scooter.transform.eulerAngles.y,
                player.transform.position,
                player.transform.eulerAngles.y);
        }

        void SyncFromNetwork()
        {
            if (network == null) return;
            float now = Time.unscaledTime;
            List<CassNetwork.RemoteScooterInfo> remote = network.RemoteScooters;

            for (int i = 0; i < remote.Count; i++)
            {
                CassNetwork.RemoteScooterInfo info = remote[i];
                if (info.ActorNumber <= 0 || info.ActorNumber == LocalActor) continue;
                if (now - info.LastSeen > staleSeconds) continue;
                ApplyProxyState(info);
            }

            pruneScratch.Clear();
            foreach (KeyValuePair<int, Proxy> pair in proxies)
            {
                bool seen = false;
                for (int i = 0; i < remote.Count; i++)
                {
                    if (remote[i].ActorNumber != pair.Key) continue;
                    seen = now - remote[i].LastSeen <= staleSeconds;
                    break;
                }
                if (!seen) pruneScratch.Add(pair.Key);
            }
            for (int i = 0; i < pruneScratch.Count; i++) DestroyProxy(pruneScratch[i]);
        }

        void ApplyProxyState(CassNetwork.RemoteScooterInfo info)
        {
            Proxy proxy;
            if (!proxies.TryGetValue(info.ActorNumber, out proxy) || proxy == null)
            {
                proxy = CreateProxy(info.ActorNumber);
                proxies[info.ActorNumber] = proxy;
            }

            proxy.lastSeen = info.LastSeen;

            if (proxy.scooterRoot != null)
            {
                proxy.scooterRoot.transform.position = info.ScooterPosition;
                proxy.scooterRoot.transform.rotation = Quaternion.Euler(0f, info.ScooterYaw, 0f);
            }
            if (proxy.riderRoot != null)
            {
                proxy.riderRoot.transform.position = info.PlayerPosition;
                proxy.riderRoot.transform.rotation = Quaternion.Euler(0f, info.PlayerYaw, 0f);
            }

            // A remote rider's fitted motor pair is published on their player
            // property; mirror it on the proxy so other clients see the front hub.
            bool wantFrontMotor = false;
            if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null)
            {
                Photon.Realtime.Player owner = PhotonNetwork.CurrentRoom.GetPlayer(info.ActorNumber);
                if (owner != null)
                {
                    Hashtable props = owner.CustomProperties;
                    object rawBuild;
                    if (props != null && props.TryGetValue(CassNetwork.PlayerUpgradePropKey, out rawBuild))
                        wantFrontMotor = ScooterUpgrades.CsvHasPair(rawBuild as string, UpgradeSection.MOTOR);
                }
            }
            if (!proxy.motorVisualReady || proxy.frontMotorPair != wantFrontMotor)
            {
                proxy.motorVisualReady = true;
                proxy.frontMotorPair = wantFrontMotor;
                if (proxy.scooterRoot != null)
                {
                    Transform frontPivot = FindDeep(proxy.scooterRoot.transform, "WHEEL_FRONT_PIVOT");
                    Transform rearPivot = FindDeep(proxy.scooterRoot.transform, "WHEEL_REAR_PIVOT");
                    ScooterMotorVisual.Apply(frontPivot, rearPivot, wantFrontMotor);
                }
            }
        }

        Proxy CreateProxy(int actorNumber)
        {
            Proxy proxy = new Proxy();
            proxy.Slot = CassSpawnLayout.SlotForActor(actorNumber);

            Vector3 bay = CassSpawnLayout.GarageSlotGround(proxy.Slot);

            proxy.scooterRoot = new GameObject("REMOTE_SCOOTER_" + actorNumber);
            proxy.scooterRoot.transform.SetParent(remoteRoot, false);
            proxy.scooterRoot.transform.position = bay + Vector3.up * 0.4f;
            proxy.scooterRoot.transform.rotation = Quaternion.Euler(0f, CassSpawnLayout.GarageSlotYaw, 0f);
            BuildScooterVisual(proxy.scooterRoot.transform);

            proxy.riderRoot = new GameObject("REMOTE_RIDER_" + actorNumber);
            proxy.riderRoot.transform.SetParent(remoteRoot, false);
            proxy.riderRoot.transform.position = CassSpawnLayout.PlayerSpawnFor(proxy.Slot);
            BuildRiderVisual(proxy.riderRoot.transform);

            SetLayerRecursive(proxy.scooterRoot, 2);
            SetLayerRecursive(proxy.riderRoot, 2);
            return proxy;
        }

        void BuildScooterVisual(Transform parent)
        {
            if (scooter == null) return;
            foreach (Transform child in scooter.transform)
            {
                GameObject clone = Instantiate(child.gameObject, parent, false);
                clone.name = child.name;
                clone.transform.localPosition = child.localPosition;
                clone.transform.localRotation = child.localRotation;
                clone.transform.localScale = child.localScale;
                StripRuntimeComponents(clone);
            }
        }

        void BuildRiderVisual(Transform parent)
        {
            Transform source = null;
            if (player != null)
            {
                PlayerRig rig = player.GetComponent<PlayerRig>();
                if (rig != null) source = rig.modelRoot;
            }

            if (source == null)
            {
                GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                capsule.name = "RIDER_PLACEHOLDER";
                capsule.transform.SetParent(parent, false);
                capsule.transform.localPosition = new Vector3(0f, 0.72f, 0f);
                capsule.transform.localScale = new Vector3(0.5f, 0.72f, 0.5f);
                DestroyImmediateSafe(capsule.GetComponent<Collider>());
                return;
            }

            GameObject clone = Instantiate(source.gameObject, parent, false);
            clone.name = "RIDER";
            clone.transform.localPosition = source.localPosition;
            clone.transform.localRotation = source.localRotation;
            clone.transform.localScale = source.localScale;
            StripRuntimeComponents(clone);
        }

        void DestroyProxy(int actorNumber)
        {
            Proxy proxy;
            if (!proxies.TryGetValue(actorNumber, out proxy)) return;
            proxies.Remove(actorNumber);
            if (proxy == null) return;
            if (proxy.scooterRoot != null) Destroy(proxy.scooterRoot);
            if (proxy.riderRoot != null) Destroy(proxy.riderRoot);
        }

        public void ClearProxies()
        {
            foreach (KeyValuePair<int, Proxy> pair in proxies)
            {
                if (pair.Value == null) continue;
                if (pair.Value.scooterRoot != null) Destroy(pair.Value.scooterRoot);
                if (pair.Value.riderRoot != null) Destroy(pair.Value.riderRoot);
            }
            proxies.Clear();
        }

        void OnDestroy() { ClearProxies(); }

        // A proxy must never take part in physics: the local scooter's ground probe
        // and the player capsule would otherwise collide with a copy of themselves.
        static void StripRuntimeComponents(GameObject root)
        {
            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++) DestroyImmediateSafe(colliders[i]);

            Rigidbody[] bodies = root.GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < bodies.Length; i++) DestroyImmediateSafe(bodies[i]);

            AudioSource[] audio = root.GetComponentsInChildren<AudioSource>(true);
            for (int i = 0; i < audio.Length; i++) DestroyImmediateSafe(audio[i]);

            Light[] lights = root.GetComponentsInChildren<Light>(true);
            for (int i = 0; i < lights.Length; i++) DestroyImmediateSafe(lights[i]);

            MonoBehaviour[] behaviours = root.GetComponentsInChildren<MonoBehaviour>(true);
            for (int i = 0; i < behaviours.Length; i++) DestroyImmediateSafe(behaviours[i]);
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        static void DestroyImmediateSafe(Object target)
        {
            if (target == null) return;
            // Freshly cloned proxy parts are not referenced anywhere else, so the
            // immediate destroy is safe and keeps a stripped copy from existing for
            // a frame with live colliders.
            Object.DestroyImmediate(target);
        }

        static void SetLayerRecursive(GameObject root, int layer)
        {
            root.layer = layer;
            foreach (Transform t in root.transform) SetLayerRecursive(t.gameObject, layer);
        }
    }
}
