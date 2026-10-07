using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ClashPet {
    public sealed class StatusSnapshot {
        public bool Online, Tun;
        public string Mode = "", Node = "", Group = "", Transport = "", Error = "connecting";
        public double Down, Up;
        public string CapturedAtUtc = DateTime.UtcNow.ToString("o");
        public Dictionary<string, object> Proxies = new Dictionary<string, object>();
        public string Report() {
            return new JavaScriptSerializer().Serialize(new {
                schemaVersion = 1, capturedAtUtc = CapturedAtUtc, online = Online, mode = Mode, transport = Transport,
                tunEnabled = Online ? (bool?)Tun : null,
                traffic = new { downloadBytesPerSecond = Online ? (double?)Down : null, uploadBytesPerSecond = Online ? (double?)Up : null },
                groupSelected = Group != "", nodeResolved = Node != "", error = Error,
                redacted = new[] { "nodeName", "groupName", "controllerAddress", "pipeName", "secret" },
                scope = "Mihomo core; online does not imply system proxy or Internet connectivity"
            });
        }
    }

    public sealed class Endpoint {
        public string Address = "http://127.0.0.1:9090";
        public string Secret = "";
        public string Pipe = "";

        public static string Scalar(string yaml, string key) {
            var match = Regex.Match(yaml, "^" + Regex.Escape(key) + @":[ \t]*([^\r\n]*)", RegexOptions.Multiline);
            if (!match.Success) return "";
            string value = match.Groups[1].Value.Trim();
            if (value.StartsWith("\"")) {
                var quoted = Regex.Match(value, "^\"(?:\\\\.|[^\"\\\\])*\"");
                if (!quoted.Success) throw new FormatException("配置中的字符串未闭合");
                return new JavaScriptSerializer().Deserialize<string>(quoted.Value);
            }
            if (value.StartsWith("'")) {
                var quoted = Regex.Match(value, "^'((?:''|[^'])*)'");
                if (!quoted.Success) throw new FormatException("配置中的字符串未闭合");
                return quoted.Groups[1].Value.Replace("''", "'");
            }
            return Regex.Replace(value, @"\s+#.*$", "").Trim();
        }

        public static Endpoint Discover() {
            string root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            foreach (string folder in new[] { "io.github.clash-verge-rev.clash-verge-rev", "io.github.clash-verge.clash-verge" }) {
                foreach (string name in new[] { "clash-verge.yaml", "config.yaml" }) {
                    string path = Path.Combine(root, folder, name);
                    if (!File.Exists(path)) continue;
                    string yaml = File.ReadAllText(path);
                    string address = Scalar(yaml, "external-controller");
                    string pipe = Scalar(yaml, "external-controller-pipe");
                    if (address.Length == 0 && pipe.Length == 0) continue;
                    var result = new Endpoint { Secret = Scalar(yaml, "secret"), Pipe = pipe.Length == 0 ? "" : RunningPipe(pipe, Directory.GetFiles(@"\\.\pipe\")) };
                    if (address.Length > 0) result.Address = ValidateAddress(address);
                    return result;
                }
            }
            return new Endpoint();
        }

        internal static string RunningPipe(string configured, IEnumerable<string> available) {
            var pipes = new HashSet<string>(available, StringComparer.OrdinalIgnoreCase);
            if (pipes.Contains(configured)) return configured;
            const string sidecar = @"\\.\pipe\verge-mihomo-sidecar-release-";
            // Service mode uses production- with the same installation suffix; never select another instance.
            if (configured.StartsWith(sidecar, StringComparison.OrdinalIgnoreCase)) {
                string service = @"\\.\pipe\verge-mihomo-production-" + configured.Substring(sidecar.Length);
                if (pipes.Contains(service)) return service;
            }
            return configured;
        }

        public static string ValidateAddress(string address) {
            if (!address.Contains("://")) address = "http://" + address;
            Uri uri;
            if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.Scheme != "http" ||
                !(uri.IsLoopback || uri.Host == "0.0.0.0" || uri.Host == "[::]") ||
                uri.AbsolutePath != "/" || uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "")
                throw new ArgumentException("请输入本机 HTTP 地址，例如 127.0.0.1:9090");
            return "http://" + (uri.Host.Contains(":") ? "[::1]" : "127.0.0.1") + ":" + uri.Port;
        }
    }

    public static class Api {
        static readonly HttpClient Http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });
        public static Dictionary<string, object> Json(string value) {
            return new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(value);
        }
        public static string Str(Dictionary<string, object> obj, string key) {
            object value; return obj.TryGetValue(key, out value) && value != null ? value.ToString() : "";
        }
        public static async Task<StatusSnapshot> ReadStatus(Endpoint endpoint, string observedGroup) {
            var state = new StatusSnapshot { Transport = endpoint.Pipe.Length > 0 ? "named-pipe" : "http" };
            try {
                var configTask = Get(endpoint, "/configs");
                var proxiesTask = Get(endpoint, "/proxies");
                var trafficTask = Get(endpoint, "/traffic");
                await Task.WhenAll(configTask, proxiesTask, trafficTask);
                state.Mode = Str(configTask.Result, "mode").ToLowerInvariant();
                state.Proxies = (Dictionary<string, object>)proxiesTask.Result["proxies"];
                state.Group = state.Mode == "global" ? "GLOBAL" : state.Mode == "direct" ? "" : observedGroup;
                // ponytail: rule mode observes one group; per-connection routing requires a separate inspector.
                if (state.Mode == "rule" && state.Group == "") state.Group = state.Proxies.Keys.FirstOrDefault(k => k != "GLOBAL" && state.Proxies[k] is Dictionary<string, object> && ((Dictionary<string, object>)state.Proxies[k]).ContainsKey("all")) ?? "";
                state.Node = state.Mode == "direct" ? "DIRECT · 直连" : state.Proxies.ContainsKey(state.Group) ? Resolve(state.Proxies, state.Group) : "";
                state.Down = Convert.ToDouble(trafficTask.Result["down"]); state.Up = Convert.ToDouble(trafficTask.Result["up"]);
                object tun;
                if (configTask.Result.TryGetValue("tun", out tun) && tun is Dictionary<string, object>) state.Tun = Str((Dictionary<string, object>)tun, "enable").Equals("True", StringComparison.OrdinalIgnoreCase);
                state.Online = true; state.Error = "";
            } catch (Exception error) {
                return new StatusSnapshot { Transport = state.Transport, Error = error.Message.Contains("401") || error.Message.Contains("403") ? "authentication_failed" : "controller_unavailable" };
            }
            return state;
        }
        public static async Task<Dictionary<string, object>> Get(Endpoint endpoint, string path) {
            if (endpoint.Pipe.Length > 0) return await Task.Run(() => PipeGet(endpoint, path));
            using (var timeout = new CancellationTokenSource(3500))
            using (var request = new HttpRequestMessage(HttpMethod.Get, endpoint.Address + path)) {
                if (endpoint.Secret.Length > 0) request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", endpoint.Secret);
                using (var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)) {
                    response.EnsureSuccessStatusCode();
                    using (var stream = await response.Content.ReadAsStreamAsync())
                    using (timeout.Token.Register(() => stream.Dispose()))
                    using (var reader = new StreamReader(stream)) {
                        return Json(path == "/traffic" ? await reader.ReadLineAsync() : await reader.ReadToEndAsync());
                    }
                }
            }
        }
        static string Line(Stream stream) {
            var bytes = new List<byte>();
            int b;
            while ((b = stream.ReadByte()) != -1 && b != 10) {
                if (bytes.Count > 16384) throw new IOException("API 响应头过长");
                if (b != 13) bytes.Add((byte)b);
            }
            if (b == -1 && bytes.Count == 0) throw new EndOfStreamException();
            return Encoding.ASCII.GetString(bytes.ToArray());
        }
        internal static string ReadResponse(Stream stream, bool firstLine) {
            string status = Line(stream);
            if (!Regex.IsMatch(status, @"^HTTP/1\.[01] 2\d\d(?: |$)")) throw new IOException("API: " + status);
            bool chunked = false; long length = -1;
            for (int i = 0; ; i++) {
                if (i > 100) throw new IOException("API 响应头过多");
                string line = Line(stream); if (line == "") break;
                if (line.StartsWith("Transfer-Encoding:", StringComparison.OrdinalIgnoreCase)) chunked = line.ToLowerInvariant().Contains("chunked");
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) length = long.Parse(line.Substring(15).Trim());
            }
            using (var output = new MemoryStream()) {
                while (true) {
                    long count = chunked ? Convert.ToInt64(Line(stream).Split(';')[0], 16) : length;
                    if (count == 0) {
                        if (chunked) for (int trailer = 0; Line(stream) != ""; trailer++) if (trailer > 100) throw new IOException("API 尾部过长");
                        break;
                    }
                    for (long i = 0; count < 0 || i < count; i++) {
                        int b = stream.ReadByte();
                        if (b == -1) { if (count >= 0) throw new EndOfStreamException(); break; }
                        if (firstLine && b == 10) return Encoding.UTF8.GetString(output.ToArray());
                        output.WriteByte((byte)b);
                        if (output.Length > 8 * 1024 * 1024) throw new IOException("API 响应过大");
                    }
                    if (!chunked) break;
                    if (Line(stream) != "") throw new IOException("无效的 HTTP 分块");
                }
                return Encoding.UTF8.GetString(output.ToArray());
            }
        }
        static Dictionary<string, object> PipeGet(Endpoint endpoint, string path) {
            const string prefix = @"\\.\pipe\";
            if (!endpoint.Pipe.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new IOException("仅支持本机命名管道");
            if (endpoint.Secret.IndexOfAny(new[] { '\r', '\n' }) >= 0) throw new IOException("无效的 API 密钥");
            using (var pipe = new NamedPipeClientStream(".", endpoint.Pipe.Substring(prefix.Length), PipeDirection.InOut, PipeOptions.Asynchronous))
            using (var timer = new Timer(_ => pipe.Dispose(), null, 3500, Timeout.Infinite)) {
                pipe.Connect(1500);
                string header = "GET " + path + " HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n";
                if (endpoint.Secret.Length > 0) header += "Authorization: Bearer " + endpoint.Secret + "\r\n";
                byte[] data = Encoding.UTF8.GetBytes(header + "\r\n");
                pipe.Write(data, 0, data.Length); pipe.Flush();
                return Json(ReadResponse(pipe, path == "/traffic"));
            }
        }
        public static string Speed(double value) {
            value = Math.Max(0, value);
            string[] units = { "B/s", "KB/s", "MB/s", "GB/s" };
            int i = 0; while (value >= 1024 && i < units.Length - 1) { value /= 1024; i++; }
            return value.ToString(i == 0 ? "0" : "0.0", System.Globalization.CultureInfo.InvariantCulture) + " " + units[i];
        }
        public static string Resolve(Dictionary<string, object> proxies, string name) {
            var visited = new HashSet<string>();
            while (visited.Add(name)) {
                object entry;
                if (!proxies.TryGetValue(name, out entry) || !(entry is Dictionary<string, object>)) return name;
                var proxy = (Dictionary<string, object>)entry;
                string next = Str(proxy, "now");
                if (next == "") return Str(proxy, "type") == "LoadBalance" ? name + " · 负载均衡" : name;
                name = next;
            }
            return "策略组循环";
        }
        public static void SelfTest() {
            Action<bool> check = value => { if (!value) throw new Exception("Self-test failed"); };
            check(Speed(1024) == "1.0 KB/s" && Speed(-1) == "0 B/s");
            var report = new StatusSnapshot { Online = true, Node = "PRIVATE-NODE", Group = "PRIVATE-GROUP", Mode = "rule" }.Report();
            check(!report.Contains("PRIVATE") && Str(Json(report), "mode") == "rule");
            check(Json(new StatusSnapshot().Report())["tunEnabled"] == null);
            check(Endpoint.Scalar("secret: 'ab#cd' # comment\n", "secret") == "ab#cd");
            check(Endpoint.Scalar("external-controller:\nsecret: foo", "external-controller") == "");
            check(Endpoint.Scalar("secret: \"a\\\"b\" # comment", "secret") == "a\"b");
            check(Endpoint.ValidateAddress("0.0.0.0:9090") == "http://127.0.0.1:9090");
            string configured = @"\\.\pipe\verge-mihomo-sidecar-release-abc123";
            string running = @"\\.\pipe\verge-mihomo-production-abc123";
            check(Endpoint.RunningPipe(configured, new[] { running }) == running);
            check(Endpoint.RunningPipe(configured, new[] { configured, running }) == configured);
            check(Endpoint.RunningPipe(configured, new[] { @"\\.\pipe\verge-mihomo-production-other-user" }) == configured);
            bool rejected = false; try { Endpoint.ValidateAddress("https://example.com"); } catch (ArgumentException) { rejected = true; } check(rejected);
            var proxies = Json("{\"A\":{\"now\":\"B\"},\"B\":{\"now\":\"Tokyo\"},\"Tokyo\":{\"type\":\"ss\"}}");
            check(Resolve(proxies, "A") == "Tokyo");
            proxies["B"] = Json("{\"now\":\"A\"}"); check(Resolve(proxies, "A") == "策略组循环");
            foreach (string body in new[] { "HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\n{}", "HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n1\r\n{\r\n1\r\n}\r\n0\r\n\r\n" })
                using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(body))) check(ReadResponse(stream, false) == "{}");
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n3\r\n{}\n\r\n"))) check(ReadResponse(stream, true) == "{}");
            TestTransport(false); TestTransport(true);
            var offline = ReadStatus(new Endpoint { Pipe = @"\\.\pipe\clash-pet-missing-" + Guid.NewGuid().ToString("N") }, "").GetAwaiter().GetResult();
            check(!offline.Online && offline.Mode == "" && offline.Error == "controller_unavailable");
            check(((Dictionary<string, object>)Json(offline.Report())["traffic"])["downloadBytesPerSecond"] == null);
        }
        static void Reply(Stream stream) {
            string request = Line(stream), header; bool authenticated = false;
            while ((header = Line(stream)) != "") if (header == "Authorization: Bearer test-key") authenticated = true;
            if (!authenticated) throw new Exception("Missing authorization header");
            string body = request.Contains("/traffic ") ? "{\"up\":1024,\"down\":2048}\n" : request.Contains("/configs ") ? "{\"mode\":\"rule\"}" : "{\"proxies\":{\"GLOBAL\":{\"now\":\"Tokyo\"}}}";
            byte[] bytes = Encoding.UTF8.GetBytes(body);
            string response = "HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n" + bytes.Length.ToString("X") + "\r\n" + body + "\r\n0\r\n\r\n";
            bytes = Encoding.UTF8.GetBytes(response);
            try { stream.Write(bytes, 0, bytes.Length); stream.Flush(); }
            catch (IOException) { if (!request.Contains("/traffic ")) throw; } // A traffic reader closes after its first frame.
        }
        static void TestTransport(bool namedPipe) {
            var endpoint = new Endpoint { Secret = "test-key" };
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            string pipeName = "clash-pet-test-" + Guid.NewGuid().ToString("N");
            if (namedPipe) endpoint.Pipe = @"\\.\pipe\" + pipeName;
            else { listener.Start(); endpoint.Address = "http://127.0.0.1:" + ((System.Net.IPEndPoint)listener.LocalEndpoint).Port; }
            var server = Task.Run(() => {
                for (int i = 0; i < 3; i++) {
                    if (namedPipe) {
                        using (var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous)) {
                            pipe.WaitForConnection(); Reply(pipe);
                        }
                    } else using (var socket = listener.AcceptTcpClient()) { using (var stream = socket.GetStream()) Reply(stream); }
                }
            });
            try {
                var state = ReadStatus(endpoint, "GLOBAL").GetAwaiter().GetResult();
                if (!state.Online || state.Mode != "rule" || state.Node != "Tokyo" || state.Down != 2048) throw new Exception("Status snapshot transport failed: " + state.Error);
                if (!server.Wait(5000)) throw new Exception("Mock server timed out");
            } catch { if (server.IsFaulted) throw server.Exception; throw; }
            finally { listener.Stop(); }
        }
    }
}
