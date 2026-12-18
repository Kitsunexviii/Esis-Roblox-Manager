using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace EsisRobloxManager
{
    public class RobloxUser
    {
        public long Id;
        public string Name;
        public string DisplayName;
    }

    public class AssetInfo
    {
        public long AssetId;
        public string Name;
        public string CreatorName;
    }

    public class OutfitSummary
    {
        public long Id;
        public string Name;
    }

    public class OutfitDetailsResult
    {
        public Dictionary<string, object> RawDetails;
        public string ApiVersion;
    }

    public class OutfitMatch
    {
        public long OutfitId;
        public string Name;
        public string ApiVersion;
        public string AvatarType;
        public int BeforeCount;
        public int AfterCount;
        public int RemovedCount;
        public Dictionary<string, object> RawDetails;
        public bool Selected = true;
        public string Status = "Ready";
    }

    public class VerifyResult
    {
        public bool Ok;
        public List<string> Issues = new List<string>();
    }

    public class RobloxInstall
    {
        public string Label;
        public string ExecutablePath;
        public string Version;
    }

    public static class CookieStore
    {
        private static string StoreDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "EsisRobloxManager");
            }
        }

        private static string StorePath
        {
            get { return Path.Combine(StoreDir, "session.dat"); }
        }

        public static string BackupsDir
        {
            get
            {
                string dir = Path.Combine(StoreDir, "Backups");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static void SaveCookie(string cookie)
        {
            if (!Directory.Exists(StoreDir)) Directory.CreateDirectory(StoreDir);
            byte[] plain = Encoding.UTF8.GetBytes((cookie ?? "").Trim());
            byte[] encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(StorePath, encrypted);
        }

        public static string LoadCookie()
        {
            try
            {
                if (!File.Exists(StorePath)) return "";
                byte[] encrypted = File.ReadAllBytes(StorePath);
                byte[] plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plain).Trim();
            }
            catch
            {
                return "";
            }
        }

        public static void ClearCookie()
        {
            try
            {
                if (File.Exists(StorePath)) File.Delete(StorePath);
            }
            catch { }
        }
    }

    public class SavedAccount
    {
        public long UserId;
        public string Username;
        public string DisplayName;
        public string Cookie;
    }

    public static class AccountStore
    {
        private static readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        private static string StoreDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "EsisRobloxManager");
            }
        }

        private static string AccountsPath
        {
            get { return Path.Combine(StoreDir, "accounts.dat"); }
        }

        public static List<SavedAccount> LoadAll()
        {
            try
            {
                if (!File.Exists(AccountsPath)) return new List<SavedAccount>();
                byte[] encrypted = File.ReadAllBytes(AccountsPath);
                byte[] plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                string text = Encoding.UTF8.GetString(plain);
                List<SavedAccount> list = _json.Deserialize<List<SavedAccount>>(text);
                return list ?? new List<SavedAccount>();
            }
            catch
            {
                return new List<SavedAccount>();
            }
        }

        public static void SaveAll(List<SavedAccount> accounts)
        {
            if (!Directory.Exists(StoreDir)) Directory.CreateDirectory(StoreDir);
            string text = _json.Serialize(accounts ?? new List<SavedAccount>());
            byte[] plain = Encoding.UTF8.GetBytes(text);
            byte[] encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(AccountsPath, encrypted);
        }

        public static void SaveOrUpdate(RobloxUser user, string cookie)
        {
            if (user == null || string.IsNullOrEmpty(cookie)) return;
            List<SavedAccount> list = LoadAll();
            SavedAccount existing = list.FirstOrDefault(a => a.UserId == user.Id);
            if (existing != null)
            {
                existing.Username = user.Name;
                existing.DisplayName = user.DisplayName;
                existing.Cookie = cookie.Trim();
            }
            else
            {
                list.Add(new SavedAccount
                {
                    UserId = user.Id,
                    Username = user.Name,
                    DisplayName = user.DisplayName,
                    Cookie = cookie.Trim()
                });
            }
            SaveAll(list);
        }

        public static void Remove(long userId)
        {
            List<SavedAccount> list = LoadAll();
            list.RemoveAll(a => a.UserId == userId);
            SaveAll(list);
        }
    }

    public static class MultiRobloxManager
    {
        private static Mutex _singletonMutex = null;

        public static bool IsEnabled
        {
            get { return _singletonMutex != null; }
        }

        public static bool Enable(out string statusMessage)
        {
            if (_singletonMutex != null)
            {
                statusMessage = "Multi-Roblox is already active.";
                return true;
            }

            try
            {
                bool createdNew;
                Mutex m = new Mutex(true, "ROBLOX_singletonMutex", out createdNew);
                if (!createdNew)
                {
                    m.Close();
                    statusMessage = "Roblox is already running! Close all open Roblox windows first, then click Enable Multi-Roblox again.";
                    return false;
                }

                _singletonMutex = m;
                statusMessage = "Multi-Roblox is ACTIVE! You can now launch multiple Roblox accounts at once while this app stays open.";
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "Could not enable Multi-Roblox: " + ex.Message;
                return false;
            }
        }

        public static void Disable()
        {
            if (_singletonMutex != null)
            {
                try { _singletonMutex.ReleaseMutex(); } catch { }
                try { _singletonMutex.Close(); } catch { }
                _singletonMutex = null;
            }
        }
    }

    public static class RobloxLocator
    {
        public static List<RobloxInstall> FindInstallations()
        {
            var list = new List<RobloxInstall>();
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            // Bloxstrap
            string bloxstrap = Path.Combine(localAppData, "Bloxstrap", "Bloxstrap.exe");
            if (File.Exists(bloxstrap))
            {
                list.Add(new RobloxInstall { Label = "Bloxstrap", ExecutablePath = bloxstrap, Version = "Custom Bootstrapper" });
            }

            // Fishstrap
            string fishstrap = Path.Combine(localAppData, "Fishstrap", "Fishstrap.exe");
            if (File.Exists(fishstrap))
            {
                list.Add(new RobloxInstall { Label = "Fishstrap", ExecutablePath = fishstrap, Version = "Custom Bootstrapper" });
            }

            // Standard Roblox Player
            string versionsDir = Path.Combine(localAppData, "Roblox", "Versions");
            if (Directory.Exists(versionsDir))
            {
                string bestExe = null;
                string bestVer = "";
                DateTime bestTime = DateTime.MinValue;

                foreach (string dir in Directory.GetDirectories(versionsDir))
                {
                    string exe = Path.Combine(dir, "RobloxPlayerBeta.exe");
                    if (File.Exists(exe))
                    {
                        DateTime wt = File.GetLastWriteTimeUtc(exe);
                        if (wt > bestTime)
                        {
                            bestTime = wt;
                            bestExe = exe;
                            bestVer = Path.GetFileName(dir);
                        }
                    }
                }

                if (bestExe != null)
                {
                    list.Add(new RobloxInstall { Label = "Roblox Player", ExecutablePath = bestExe, Version = bestVer });
                }
            }

            return list;
        }
    }

    public class RobloxClient
    {
        private readonly JavaScriptSerializer _json;
        private string _cookie = "";
        private string _csrfToken = null;
        private string _winningPatchStrategy = null;

        public Action<string> OnLog;

        public RobloxClient()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            _json = new JavaScriptSerializer();
            _json.MaxJsonLength = int.MaxValue;
        }

        public void SetCookie(string rawCookie)
        {
            string cleaned = (rawCookie ?? "").Trim();
            if (cleaned.StartsWith(".ROBLOSECURITY=", StringComparison.OrdinalIgnoreCase))
            {
                cleaned = cleaned.Substring(".ROBLOSECURITY=".Length).Trim();
            }
            _cookie = cleaned;
            _csrfToken = null;
        }

        public bool HasCookie
        {
            get { return !string.IsNullOrEmpty(_cookie); }
        }

        private void Log(string msg)
        {
            if (OnLog != null) OnLog(msg);
        }

        public static long ParseAssetId(string input, out string error)
        {
            error = null;
            string text = (input ?? "").Trim();
            if (text.Length == 0)
            {
                error = "Please enter an accessory ID or Roblox catalog link.";
                return 0;
            }

            long numeric;
            if (Regex.IsMatch(text, @"^\d+$") && long.TryParse(text, out numeric) && numeric > 0)
            {
                return numeric;
            }

            if (Regex.IsMatch(text, @"/bundles/\d+", RegexOptions.IgnoreCase))
            {
                error = "That's a bundle link. Please enter the individual accessory's item ID.";
                return 0;
            }

            Match m = Regex.Match(text, @"roblox\.com/(?:[a-z]{2}(?:-[a-z]{2})?/)?catalog/(\d+)", RegexOptions.IgnoreCase);
            if (!m.Success) m = Regex.Match(text, @"[?&]id=(\d+)", RegexOptions.IgnoreCase);

            if (m.Success && long.TryParse(m.Groups[1].Value, out numeric) && numeric > 0)
            {
                return numeric;
            }

            error = "Could not find an item ID. Paste a number (e.g. 14240226992) or a roblox.com/catalog/... URL.";
            return 0;
        }

        private HttpWebResponse SendRequest(string method, string url, string jsonBody, bool needsCsrf)
        {
            bool csrfRetried = false;
            int rateLimitRetries = 0;
            int serverRetries = 0;

            while (true)
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = method;
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) EsisRobloxManager/1.0";
                req.Accept = "application/json";
                req.Timeout = 20000;
                req.ReadWriteTimeout = 20000;

                if (!string.IsNullOrEmpty(_cookie))
                {
                    req.Headers["Cookie"] = ".ROBLOSECURITY=" + _cookie;
                }
                if (needsCsrf && !string.IsNullOrEmpty(_csrfToken))
                {
                    req.Headers["X-CSRF-Token"] = _csrfToken;
                }

                if (jsonBody != null)
                {
                    byte[] data = Encoding.UTF8.GetBytes(jsonBody);
                    req.ContentType = "application/json";
                    req.ContentLength = data.Length;
                    using (Stream stream = req.GetRequestStream())
                    {
                        stream.Write(data, 0, data.Length);
                    }
                }

                HttpWebResponse resp = null;
                try
                {
                    resp = (HttpWebResponse)req.GetResponse();
                    string token = resp.Headers["x-csrf-token"];
                    if (!string.IsNullOrEmpty(token)) _csrfToken = token;
                    return resp;
                }
                catch (WebException ex)
                {
                    resp = ex.Response as HttpWebResponse;
                    if (resp == null) throw;

                    int code = (int)resp.StatusCode;
                    string token = resp.Headers["x-csrf-token"];
                    if (!string.IsNullOrEmpty(token)) _csrfToken = token;

                    if (code == 403 && needsCsrf && !string.IsNullOrEmpty(token) && !csrfRetried)
                    {
                        resp.Close();
                        csrfRetried = true;
                        continue;
                    }

                    if (code == 429 && rateLimitRetries < 4)
                    {
                        resp.Close();
                        rateLimitRetries++;
                        int waitMs = Math.Min(4000 * (int)Math.Pow(2, rateLimitRetries - 1), 32000);
                        Log("Rate limited by Roblox (429); waiting " + (waitMs / 1000) + "s...");
                        Thread.Sleep(waitMs);
                        continue;
                    }

                    if (code >= 500 && code <= 504 && serverRetries < 2)
                    {
                        resp.Close();
                        serverRetries++;
                        Thread.Sleep(1500 * serverRetries);
                        continue;
                    }

                    return resp;
                }
            }
        }

        private string ReadBody(HttpWebResponse resp)
        {
            using (Stream s = resp.GetResponseStream())
            {
                if (s == null) return "";
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                {
                    return sr.ReadToEnd();
                }
            }
        }

        private string ExtractError(string body, int status)
        {
            try
            {
                Dictionary<string, object> obj = _json.Deserialize<Dictionary<string, object>>(body);
                if (obj != null)
                {
                    if (obj.ContainsKey("errors") && obj["errors"] is ArrayList)
                    {
                        var msgs = new List<string>();
                        foreach (object item in (ArrayList)obj["errors"])
                        {
                            Dictionary<string, object> errObj = item as Dictionary<string, object>;
                            if (errObj != null && errObj.ContainsKey("message"))
                            {
                                msgs.Add(Convert.ToString(errObj["message"]));
                            }
                        }
                        if (msgs.Count > 0) return string.Join("; ", msgs.ToArray());
                    }
                    if (obj.ContainsKey("message")) return Convert.ToString(obj["message"]);
                }
            }
            catch { }
            return body.Length > 200 ? body.Substring(0, 200) : (body.Length > 0 ? body : "HTTP " + status);
        }

        public RobloxUser GetAuthenticatedUser()
        {
            if (string.IsNullOrEmpty(_cookie))
            {
                throw new Exception("No Roblox session cookie saved. Open the Account tab to sign in.");
            }

            using (HttpWebResponse resp = SendRequest("GET", "https://users.roblox.com/v1/users/authenticated", null, false))
            {
                string body = ReadBody(resp);
                int code = (int)resp.StatusCode;
                if (code == 401) throw new Exception("Your saved session cookie is invalid or expired.");
                if (code < 200 || code >= 300) throw new Exception("Login check failed (" + code + "): " + ExtractError(body, code));

                Dictionary<string, object> d = _json.Deserialize<Dictionary<string, object>>(body);
                return new RobloxUser
                {
                    Id = Convert.ToInt64(d["id"]),
                    Name = Convert.ToString(d["name"]),
                    DisplayName = d.ContainsKey("displayName") ? Convert.ToString(d["displayName"]) : Convert.ToString(d["name"])
                };
            }
        }

        public AssetInfo GetAssetInfo(long assetId)
        {
            using (HttpWebResponse resp = SendRequest("GET", "https://economy.roblox.com/v2/assets/" + assetId + "/details", null, false))
            {
                string body = ReadBody(resp);
                int code = (int)resp.StatusCode;
                if (code < 200 || code >= 300) throw new Exception("Could not load item " + assetId + " (" + code + "): " + ExtractError(body, code));

                Dictionary<string, object> d = _json.Deserialize<Dictionary<string, object>>(body);
                string creator = "";
                if (d.ContainsKey("Creator") && d["Creator"] is Dictionary<string, object>)
                {
                    Dictionary<string, object> c = (Dictionary<string, object>)d["Creator"];
                    if (c.ContainsKey("Name")) creator = Convert.ToString(c["Name"]);
                }

                return new AssetInfo
                {
                    AssetId = d.ContainsKey("AssetId") ? Convert.ToInt64(d["AssetId"]) : assetId,
                    Name = d.ContainsKey("Name") ? Convert.ToString(d["Name"]) : "Item " + assetId,
                    CreatorName = creator
                };
            }
        }

        public List<OutfitSummary> GetAllEditableOutfits(long userId)
        {
            var results = new List<OutfitSummary>();
            var seenIds = new HashSet<long>();
            var seenTokens = new HashSet<string>();
            string token = null;

            while (true)
            {
                string url = "https://avatar.roblox.com/v2/avatar/users/" + userId + "/outfits?itemsPerPage=50&isEditable=true";
                if (!string.IsNullOrEmpty(token))
                {
                    url += "&paginationToken=" + Uri.EscapeDataString(token);
                }

                using (HttpWebResponse resp = SendRequest("GET", url, null, false))
                {
                    string body = ReadBody(resp);
                    int code = (int)resp.StatusCode;
                    if (code < 200 || code >= 300) throw new Exception("Could not list outfits (" + code + "): " + ExtractError(body, code));

                    Dictionary<string, object> d = _json.Deserialize<Dictionary<string, object>>(body);
                    ArrayList batch = d.ContainsKey("data") ? d["data"] as ArrayList : null;
                    if (batch == null || batch.Count == 0) break;

                    foreach (object item in batch)
                    {
                        Dictionary<string, object> o = item as Dictionary<string, object>;
                        if (o == null || !o.ContainsKey("id")) continue;
                        long id = Convert.ToInt64(o["id"]);
                        if (seenIds.Add(id))
                        {
                            results.Add(new OutfitSummary
                            {
                                Id = id,
                                Name = o.ContainsKey("name") ? Convert.ToString(o["name"]) : "Outfit " + id
                            });
                        }
                    }

                    string next = d.ContainsKey("paginationToken") ? Convert.ToString(d["paginationToken"]) : null;
                    if (string.IsNullOrEmpty(next) || !seenTokens.Add(next)) break;
                    token = next;
                    Thread.Sleep(220);
                }
            }

            return results;
        }

        public static Dictionary<string, object> UnwrapOutfitModel(Dictionary<string, object> raw)
        {
            if (raw != null && raw.ContainsKey("outfitModel") && raw["outfitModel"] is Dictionary<string, object>)
            {
                return (Dictionary<string, object>)raw["outfitModel"];
            }
            return raw ?? new Dictionary<string, object>();
        }

        public static long GetAssetIdFromEntry(Dictionary<string, object> asset)
        {
            if (asset == null) return 0;
            if (asset.ContainsKey("id")) return Convert.ToInt64(asset["id"]);
            if (asset.ContainsKey("assetId")) return Convert.ToInt64(asset["assetId"]);
            return 0;
        }

        public OutfitDetailsResult GetOutfitDetails(long outfitId)
        {
            using (HttpWebResponse resp = SendRequest("GET", "https://avatar.roblox.com/v4/outfits/" + outfitId + "/details", null, false))
            {
                string body = ReadBody(resp);
                int code = (int)resp.StatusCode;
                if (code >= 200 && code < 300)
                {
                    return new OutfitDetailsResult
                    {
                        RawDetails = _json.Deserialize<Dictionary<string, object>>(body),
                        ApiVersion = "v4"
                    };
                }

                if (code == 404 || code == 405 || code == 410)
                {
                    using (HttpWebResponse respV3 = SendRequest("GET", "https://avatar.roblox.com/v3/outfits/" + outfitId + "/details", null, false))
                    {
                        string bodyV3 = ReadBody(respV3);
                        int codeV3 = (int)respV3.StatusCode;
                        if (codeV3 >= 200 && codeV3 < 300)
                        {
                            return new OutfitDetailsResult
                            {
                                RawDetails = _json.Deserialize<Dictionary<string, object>>(bodyV3),
                                ApiVersion = "v3"
                            };
                        }
                        throw new Exception("Could not load outfit " + outfitId + " (" + codeV3 + "): " + ExtractError(bodyV3, codeV3));
                    }
                }

                throw new Exception("Could not load outfit " + outfitId + " (" + code + "): " + ExtractError(body, code));
            }
        }

        public Dictionary<string, object> BuildPayload(Dictionary<string, object> rawDetails, long removeAssetId, out int beforeCount, out int afterCount, out int removedCount)
        {
            Dictionary<string, object> model = UnwrapOutfitModel(rawDetails);
            ArrayList assets = model.ContainsKey("assets") ? model["assets"] as ArrayList : new ArrayList();
            if (assets == null) assets = new ArrayList();

            beforeCount = assets.Count;
            removedCount = 0;
            var filtered = new List<Dictionary<string, object>>();

            foreach (object entry in assets)
            {
                Dictionary<string, object> a = entry as Dictionary<string, object>;
                if (a == null) continue;
                long id = GetAssetIdFromEntry(a);
                if (removeAssetId > 0 && id == removeAssetId)
                {
                    removedCount++;
                    continue;
                }

                var clean = new Dictionary<string, object>();
                clean["id"] = id;
                if (a.ContainsKey("meta") && a["meta"] != null)
                {
                    clean["meta"] = a["meta"];
                }
                filtered.Add(clean);
            }

            afterCount = filtered.Count;

            var payload = new Dictionary<string, object>();
            payload["assets"] = filtered;
            if (model.ContainsKey("name")) payload["name"] = model["name"];
            if (model.ContainsKey("playerAvatarType")) payload["playerAvatarType"] = model["playerAvatarType"];
            if (model.ContainsKey("outfitType")) payload["outfitType"] = model["outfitType"];
            if (model.ContainsKey("scale")) payload["scale"] = model["scale"];
            if (model.ContainsKey("scales")) payload["scales"] = model["scales"];
            if (model.ContainsKey("bodyColors")) payload["bodyColors"] = model["bodyColors"];
            if (model.ContainsKey("bodyColor3s")) payload["bodyColor3s"] = model["bodyColor3s"];
            return payload;
        }

        public void PatchOutfit(long outfitId, string apiVersion, Dictionary<string, object> payload)
        {
            var strategies = new List<KeyValuePair<string, KeyValuePair<string, object>>>();

            if (apiVersion != "v3")
            {
                string v4 = "https://avatar.roblox.com/v4/outfits/" + outfitId;
                object assetsOnly = payload["assets"];
                strategies.Add(new KeyValuePair<string, KeyValuePair<string, object>>("v4-query-fieldMask-assets",
                    new KeyValuePair<string, object>(v4 + "?fieldMask=assets", new Dictionary<string, object> { { "assets", assetsOnly } })));
                strategies.Add(new KeyValuePair<string, KeyValuePair<string, object>>("v4-query-updateMask-assets",
                    new KeyValuePair<string, object>(v4 + "?updateMask=assets", new Dictionary<string, object> { { "assets", assetsOnly } })));
                strategies.Add(new KeyValuePair<string, KeyValuePair<string, object>>("v4-query-fieldMask-outfitModel.assets",
                    new KeyValuePair<string, object>(v4 + "?fieldMask=outfitModel.assets", new Dictionary<string, object> { { "outfitModel", new Dictionary<string, object> { { "assets", assetsOnly } } } })));
                strategies.Add(new KeyValuePair<string, KeyValuePair<string, object>>("v4-body-fieldMask-assets",
                    new KeyValuePair<string, object>(v4, new Dictionary<string, object> { { "fieldMask", "assets" }, { "assets", assetsOnly } })));
                strategies.Add(new KeyValuePair<string, KeyValuePair<string, object>>("v4-body-fieldMask-outfitModel",
                    new KeyValuePair<string, object>(v4, new Dictionary<string, object> { { "fieldMask", "assets" }, { "outfitModel", new Dictionary<string, object> { { "assets", assetsOnly } } } })));
                strategies.Add(new KeyValuePair<string, KeyValuePair<string, object>>("v4-body-fieldMask-paths",
                    new KeyValuePair<string, object>(v4, new Dictionary<string, object> { { "fieldMask", new Dictionary<string, object> { { "paths", new string[] { "assets" } } } }, { "outfitModel", new Dictionary<string, object> { { "assets", assetsOnly } } } })));
            }

            strategies.Add(new KeyValuePair<string, KeyValuePair<string, object>>("v3-full",
                new KeyValuePair<string, object>("https://avatar.roblox.com/v3/outfits/" + outfitId, payload)));

            if (!string.IsNullOrEmpty(_winningPatchStrategy))
            {
                strategies = strategies.OrderByDescending(s => s.Key == _winningPatchStrategy).ToList();
            }

            var errors = new List<string>();
            foreach (var strat in strategies)
            {
                string json = _json.Serialize(strat.Value.Value);
                using (HttpWebResponse resp = SendRequest("PATCH", strat.Value.Key, json, true))
                {
                    string body = ReadBody(resp);
                    int code = (int)resp.StatusCode;
                    if (code >= 200 && code < 300)
                    {
                        if (_winningPatchStrategy != strat.Key)
                        {
                            _winningPatchStrategy = strat.Key;
                            Log("Using Roblox update format: " + strat.Key);
                        }
                        return;
                    }

                    string err = ExtractError(body, code);
                    errors.Add("[" + strat.Key + "] " + code + ": " + err);
                    if (code != 400 && code != 404 && code != 405 && code != 410 && code != 415 && code != 422)
                    {
                        throw new Exception("Update failed (" + code + "): " + err);
                    }
                }
            }

            throw new Exception("All update formats rejected: " + string.Join(" | ", errors.ToArray()));
        }

        public VerifyResult VerifyOutfit(Dictionary<string, object> beforeRaw, Dictionary<string, object> afterRaw, long removedAssetId)
        {
            var result = new VerifyResult();
            Dictionary<string, object> b = UnwrapOutfitModel(beforeRaw);
            Dictionary<string, object> a = UnwrapOutfitModel(afterRaw);

            var beforeIds = new List<long>();
            ArrayList bAssets = b.ContainsKey("assets") ? b["assets"] as ArrayList : null;
            if (bAssets != null)
            {
                foreach (object item in bAssets)
                {
                    long id = GetAssetIdFromEntry(item as Dictionary<string, object>);
                    if (id > 0 && id != removedAssetId) beforeIds.Add(id);
                }
            }

            var afterIds = new List<long>();
            ArrayList aAssets = a.ContainsKey("assets") ? a["assets"] as ArrayList : null;
            if (aAssets != null)
            {
                foreach (object item in aAssets)
                {
                    long id = GetAssetIdFromEntry(item as Dictionary<string, object>);
                    if (id > 0) afterIds.Add(id);
                }
            }

            if (removedAssetId > 0 && afterIds.Contains(removedAssetId))
            {
                result.Issues.Add("Target item " + removedAssetId + " is still equipped.");
            }

            beforeIds.Sort();
            afterIds.Sort();
            if (beforeIds.Count != afterIds.Count)
            {
                result.Issues.Add("Asset count mismatch: expected " + beforeIds.Count + ", got " + afterIds.Count + ".");
            }
            else
            {
                for (int i = 0; i < beforeIds.Count; i++)
                {
                    if (beforeIds[i] != afterIds[i])
                    {
                        result.Issues.Add("Asset ID mismatch: expected " + beforeIds[i] + ", got " + afterIds[i] + ".");
                        break;
                    }
                }
            }

            string bType = b.ContainsKey("playerAvatarType") ? Convert.ToString(b["playerAvatarType"]) : "";
            string aType = a.ContainsKey("playerAvatarType") ? Convert.ToString(a["playerAvatarType"]) : "";
            if (!string.IsNullOrEmpty(bType) && !string.IsNullOrEmpty(aType) && bType != aType)
            {
                result.Issues.Add("Avatar type changed from " + bType + " to " + aType + ".");
            }

            string bName = b.ContainsKey("name") ? Convert.ToString(b["name"]) : "";
            string aName = a.ContainsKey("name") ? Convert.ToString(a["name"]) : "";
            if (!string.IsNullOrEmpty(bName) && !string.IsNullOrEmpty(aName) && bName != aName)
            {
                result.Issues.Add("Name changed from \"" + bName + "\" to \"" + aName + "\".");
            }

            result.Ok = (result.Issues.Count == 0);
            return result;
        }

        public string SerializeBackup(RobloxUser user, AssetInfo asset, List<OutfitMatch> matches)
        {
            var outfitList = new List<Dictionary<string, object>>();
            foreach (var m in matches)
            {
                outfitList.Add(new Dictionary<string, object>
                {
                    { "outfitId", m.OutfitId },
                    { "name", m.Name },
                    { "apiVersion", m.ApiVersion },
                    { "details", m.RawDetails }
                });
            }

            var root = new Dictionary<string, object>
            {
                { "schemaVersion", 1 },
                { "exportedAt", DateTime.UtcNow.ToString("o") },
                { "user", user != null ? new Dictionary<string, object> { { "id", user.Id }, { "name", user.Name } } : null },
                { "removedAsset", asset != null ? new Dictionary<string, object> { { "assetId", asset.AssetId }, { "name", asset.Name } } : null },
                { "outfits", outfitList }
            };

            return _json.Serialize(root);
        }
    }
}
