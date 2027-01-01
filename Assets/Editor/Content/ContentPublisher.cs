using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Promuse.Contracts.Content;
using Promuse.Net;

namespace Promuse.Content.Editor
{
    /// <summary>A step of publishing that did not work, in words an operator can act on.</summary>
    public sealed class ContentPublishException : Exception
    {
        public ContentPublishException(string message) : base(message) { }
    }

    /// <summary>
    /// 发布一份内容 / Sends a release built on this machine to a server: signs in as an administrator, registers
    /// the manifest, uploads the files the server lacks, and has it checked. Making it live is a step of
    /// its own.
    ///
    /// 不走游戏那条路 / Not through PromuseApi: that keeps its session in PlayerPrefs, which the Editor shares
    /// with Play Mode, and signing in here would replace the player's. The password and the token live in
    /// this object and go with it.
    /// </summary>
    public sealed class ContentPublisher : IDisposable
    {
        private readonly HttpClient http;

        public ContentPublisher(string baseUrl)
        {
            if (!Uri.TryCreate(baseUrl.Trim().TrimEnd('/') + "/", UriKind.Absolute, out Uri address) || address.Scheme == Uri.UriSchemeFile)
                throw new ContentPublishException($"'{baseUrl}' is not an address. It is set in Assets/Promuse.Net/Resources/ServerTarget.asset.");
            if (address.Scheme != Uri.UriSchemeHttps && !address.IsLoopback)
                throw new ContentPublishException($"{baseUrl} is not HTTPS. A password is not sent over plain HTTP except to this machine.");

            // Each request has a limit of its own (SendAsync).
            http = new HttpClient { BaseAddress = address, Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        }

        public void Dispose() => http.Dispose();

        public async Task SignInAsync(string username, string password)
        {
            string body = new JObject { ["username"] = username, ["password"] = password }.ToString();
            JToken session = await SendAsync(HttpMethod.Post, "v1/auth/login", new StringContent(body, Encoding.UTF8, "application/json"));
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (string)session["tokens"]["accessToken"]);
        }

        /// <summary>
        /// Brings the release in <paramref name="folder"/> to the server, sealed. Run again after a failure, it
        /// sends only what did not arrive.
        /// </summary>
        /// <returns>The release's id on that server.</returns>
        public async Task<string> UploadAsync(string folder, Action<string, float> progress)
        {
            byte[] manifestBytes = File.ReadAllBytes(Path.Combine(folder, "manifest.json"));
            ContentManifest manifest = ContentJson.Read(manifestBytes);
            IReadOnlyList<string> errors = ContentRules.Validate(manifest);
            if (errors.Count > 0) throw new ContentPublishException("The release is not well formed: " + string.Join(" ", errors));

            progress("Registering the release", 0f);
            JToken registered = await SendAsync(HttpMethod.Post, "v1/admin/content/releases", Json(manifestBytes));
            string id = (string)registered["release"]["releaseId"];

            List<JToken> missing = registered["missing"].ToList();
            long total = Math.Max(1, missing.Sum(file => (long)file["size"])), sent = 0;

            for (int i = 0; i < missing.Count; i++)
            {
                string name = (string)missing[i]["name"], sha256 = (string)missing[i]["sha256"];
                progress($"Uploading {name} ({i + 1}/{missing.Count})", (float)sent / total);

                using (FileStream file = File.OpenRead(Path.Combine(folder, "files", sha256)))
                {
                    var content = new StreamContent(file);
                    content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                    await SendAsync(HttpMethod.Put, $"v1/admin/content/files/{manifest.Platform}/{sha256}", content, bytes: file.Length);
                }

                sent += (long)missing[i]["size"];
            }

            progress("The server is checking the release", 1f);
            await SendAsync(HttpMethod.Post, $"v1/admin/content/releases/{id}/seal", null);
            return id;
        }

        /// <summary>Makes a sealed release live for the build it was made for.</summary>
        public async Task ActivateAsync(string releaseId, string note)
        {
            JToken view = await SendAsync(HttpMethod.Get, "v1/admin/content", null);
            string body = new JObject { ["releaseId"] = releaseId, ["note"] = string.IsNullOrWhiteSpace(note) ? null : note.Trim() }.ToString();

            await SendAsync(HttpMethod.Post, "v1/admin/content/activate", new StringContent(body, Encoding.UTF8, "application/json"),
                            $"W/\"{(int)view["version"]}\"");
        }

        // -------------------------------------------------------------------- steps

        private static HttpContent Json(byte[] bytes)
        {
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            return content;
        }

        // 断了就要停 / Two minutes, and for a file the time it takes at 50 KB a second: a connection that died
        // without a word - the laptop slept - must end by itself, under a progress bar nothing else can end.
        private async Task<JToken> SendAsync(HttpMethod method, string path, HttpContent content, string ifMatch = null, long bytes = 0)
        {
            using (var limit = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(120 + bytes / 51200.0)))
            using (var request = new HttpRequestMessage(method, path) { Content = content })
            {
                if (ifMatch != null) request.Headers.TryAddWithoutValidation("If-Match", ifMatch);

                HttpResponseMessage response;
                try
                {
                    response = await http.SendAsync(request, limit.Token);
                }
                catch (HttpRequestException e)
                {
                    throw new ContentPublishException($"{http.BaseAddress} could not be reached: {(e.InnerException ?? e).Message}");
                }
                catch (OperationCanceledException)
                {
                    throw new ContentPublishException("The server stopped answering. Publish again: only what is missing is sent.");
                }

                using (response)
                {
                    string text = await response.Content.ReadAsStringAsync();
                    if (!response.IsSuccessStatusCode) throw new ContentPublishException(Explain((int)response.StatusCode, text));

                    try
                    {
                        return string.IsNullOrEmpty(text) ? null : JToken.Parse(text);
                    }
                    catch (Newtonsoft.Json.JsonException)
                    {
                        throw new ContentPublishException($"{http.BaseAddress} answered, but not as this game's server does. Is the address right?");
                    }
                }
            }
        }

        /// <summary>
        /// What the server said was wrong, each thing on a line of its own: sealing names everything at once.
        /// </summary>
        public static string Explain(int status, string body)
        {
            try
            {
                JObject problem = JObject.Parse(body);
                var lines = new List<string> { $"{(string)problem["detail"] ?? (string)problem["title"] ?? "Refused"} (HTTP {status})" };

                if (problem["errors"] is JObject errors)
                {
                    foreach (JProperty field in errors.Properties())
                    {
                        foreach (JToken message in field.Value) lines.Add($"  {field.Name}: {message}");
                    }
                }

                return string.Join("\n", lines);
            }
            catch (Newtonsoft.Json.JsonException)
            {
                return $"The server answered HTTP {status}.";
            }
        }
    }
}
