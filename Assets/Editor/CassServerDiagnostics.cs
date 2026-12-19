using System;
using System.Net.Http;
using System.Text;
using System.Threading;
using ExitGames.Client.Photon;
using Photon.Realtime;
using UnityEditor;
using UnityEngine;

namespace CassPrototype.EditorTools
{
    // Temporary batch diagnostic: checks the configured PlayFab title and Photon
    // Realtime app id against the live services and prints one NETDIAG line each.
    public static class CassServerDiagnostics
    {
        class Callbacks : IConnectionCallbacks
        {
            public string state = "idle";
            public string cause = "";
            public string region = "";
            public string regionCode = "";
            public bool master;

            public void OnConnected() { state = "connected"; }
            public void OnConnectedToMaster() { state = "master"; master = true; }
            public void OnDisconnected(DisconnectCause c) { state = "disconnected"; cause = c.ToString(); }
            public void OnRegionListReceived(RegionHandler handler)
            {
                if (handler != null && handler.EnabledRegions != null)
                {
                    region = handler.EnabledRegions.Count + " regions";
                    if (handler.BestRegion != null) regionCode = handler.BestRegion.Code;
                    else if (handler.EnabledRegions.Count > 0) regionCode = handler.EnabledRegions[0].Code;
                }
                else region = "no regions";
            }
            public void OnCustomAuthenticationResponse(System.Collections.Generic.Dictionary<string, object> data) { }
            public void OnCustomAuthenticationFailed(string debugMessage) { cause = "custom auth failed: " + debugMessage; }
        }

        [MenuItem("CASS/Diagnostics/Server Check")]
        public static void Run()
        {
            CheckPlayFab();
            CheckPhoton("udp", ConnectionProtocol.Udp);
            CheckPhoton("wss", ConnectionProtocol.WebSocketSecure);
            Debug.Log("[CASS][NETDIAG] DONE");
        }

        static void CheckPlayFab()
        {
            try
            {
                // Bypass any local HTTP proxy: the player's browser uses the system
                // proxy, but the title check must reflect the direct API.
                using (var handler = new HttpClientHandler { UseProxy = false })
                using (var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) })
                {
                    string body = "{\"TitleId\":\"7900B\",\"CustomId\":\"cass-netdiag-" + Guid.NewGuid().ToString("N").Substring(0, 8) + "\",\"CreateAccount\":true}";
                    var content = new StringContent(body, Encoding.UTF8, "application/json");
                    var resp = http.PostAsync("https://7900B.playfabapi.com/Client/LoginWithCustomID", content).Result;
                    string text = resp.Content.ReadAsStringAsync().Result;
                    string trimmed = text.Length > 400 ? text.Substring(0, 400) : text;
                    Debug.Log("[CASS][NETDIAG] PLAYFAB status=" + (int)resp.StatusCode + " body=" + trimmed.Replace("\n", " "));
                }
            }
            catch (Exception e)
            {
                Debug.Log("[CASS][NETDIAG] PLAYFAB exception=" + e.GetType().Name + " " + e.Message);
            }
        }

        static void CheckPhoton(string label, ConnectionProtocol protocol)
        {
            LoadBalancingClient client = null;
            try
            {
                var cb = new Callbacks();
                client = new LoadBalancingClient(protocol);
                client.AppId = CassNetwork.PhotonAppIdPlaceholder;
                client.AppVersion = "1.0";
                client.NickName = "netdiag";
                client.AddCallbackTarget(cb);
                bool connectedNs = client.ConnectToNameServer();
                bool askedMaster = false;
                var deadline = DateTime.UtcNow.AddSeconds(18);
                while (DateTime.UtcNow < deadline && !cb.master && cb.cause == "")
                {
                    client.Service();
                    if (connectedNs && !askedMaster && client.State == ClientState.ConnectedToNameServer && !string.IsNullOrEmpty(cb.regionCode))
                    {
                        askedMaster = true;
                        bool req = client.ConnectToRegionMaster(cb.regionCode);
                        Debug.Log("[CASS][NETDIAG] PHOTON " + label + " region request code=" + cb.regionCode + " sent=" + req + " state=" + client.State);
                    }
                    Thread.Sleep(25);
                }
                Debug.Log("[CASS][NETDIAG] PHOTON " + label + " appId=" + client.AppId + " nsConnected=" + connectedNs +
                          " state=" + client.State + " callback=" + cb.state +
                          " cause=" + (string.IsNullOrEmpty(cb.cause) ? "-" : cb.cause) +
                          " disconnectedCause=" + client.DisconnectedCause +
                          " region=" + cb.region + " best=" + cb.regionCode + " master=" + cb.master +
                          " summary=" + client.SystemConnectionSummary);
            }
            catch (Exception e)
            {
                Debug.Log("[CASS][NETDIAG] PHOTON " + label + " exception=" + e.GetType().Name + " " + e.Message);
            }
            finally
            {
                if (client != null) client.Disconnect();
            }
        }
    }
}
