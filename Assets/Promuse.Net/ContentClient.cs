#nullable enable

using System;
using System.IO;
using System.Threading.Tasks;
using Promuse.Contracts.Config;
using Promuse.Contracts.Content;
using UnityEngine;
using UnityEngine.Networking;

namespace Promuse.Net
{
    /// <summary>What the server said about this build's content.</summary>
    public enum ContentAnswer
    {
        /// <summary>There is a release, and it is not the one the device named.</summary>
        Release,

        /// <summary>The device holds the live one.</summary>
        UpToDate,

        /// <summary>Nothing is live for this build.</summary>
        NoRelease,

        /// <summary>This build is too old for the server, whatever content it has.</summary>
        Outdated,

        /// <summary>No answer worth acting on: no network, a server error, or a server that does not know the question.</summary>
        Unreachable,
    }

    public readonly struct ContentCheck
    {
        public readonly ContentAnswer Answer;
        public readonly ContentPointer? Pointer;

        /// <summary>The server's own words, or the transport's, when there is something to say.</summary>
        public readonly string? Message;

        public ContentCheck(ContentAnswer answer, ContentPointer? pointer = null, string? message = null)
        {
            Answer = answer;
            Pointer = pointer;
            Message = message;
        }
    }

    /// <summary>
    /// 下载这一头 / Fetches content: which release is this build's, its manifest, its files. Apart from
    /// <see cref="PromuseApi"/>, which is about a player - this runs before anyone has signed in, and most of
    /// what it fetches comes from a CDN rather than the API.
    ///
    /// 谁都不信 / Nothing from an address in <see cref="ContentPointer.BaseUrls"/> is believed: the pointer came
    /// from the API over TLS and names the manifest's hash, the manifest names every file's, and what does
    /// not match is thrown away.
    /// </summary>
    public sealed class ContentClient
    {
        /// <summary>Tries at one file, over all the addresses, before the player is asked.</summary>
        public const int Attempts = 3;

        private readonly PromuseConfig config;

        /// <summary>Seconds without a byte before a download is given up. Not a limit on the whole: a slow network is not a dead one.</summary>
        public int StallSeconds { get; set; } = 20;

        public ContentClient(PromuseConfig config)
        {
            this.config = config;
        }

        /// <param name="heldManifest">The hash of the manifest the device plays from, or null.</param>
        public async Task<ContentCheck> CheckAsync(string platform, string codeHash, string? heldManifest)
        {
            using UnityWebRequest request = UnityWebRequest.Get(
                $"{config.baseUrl}/v1/content/current?platform={platform}&codeHash={codeHash}");
            request.timeout = config.timeoutSeconds;
            request.SetRequestHeader(ClientVersion.Header, Application.version);
            if (heldManifest != null) request.SetRequestHeader("If-None-Match", "\"" + heldManifest + "\"");

            await SendAsync(request);
            string text = request.downloadHandler?.text ?? "";

            switch (request.responseCode)
            {
                case 200:
                    ContentPointer? pointer = PromuseApi.TryParse<ContentPointer>(text);
                    return pointer == null || !ContentHash.IsHash(pointer.ManifestSha256) || pointer.BaseUrls == null
                        ? new ContentCheck(ContentAnswer.Unreachable, message: "The server's reply could not be read.")
                        : new ContentCheck(ContentAnswer.Release, pointer);
                case 204:
                    return new ContentCheck(ContentAnswer.NoRelease);
                case 304:
                    return new ContentCheck(ContentAnswer.UpToDate);
                case 426:
                    return new ContentCheck(ContentAnswer.Outdated, message: PromuseApi.TryParse<Promuse.Contracts.ApiProblem>(text)?.Detail);
                default:
                    return new ContentCheck(ContentAnswer.Unreachable,
                        message: request.responseCode > 0 ? "HTTP " + request.responseCode : request.error);
            }
        }

        /// <summary>The manifest's bytes, matching the pointer's hash; null when no address had them.</summary>
        public async Task<byte[]?> GetManifestAsync(ContentPointer pointer)
        {
            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                if (attempt > 0) await Task.Delay(Backoff(attempt - 1));

                foreach (string baseUrl in pointer.BaseUrls)
                {
                    using UnityWebRequest request = UnityWebRequest.Get(Join(baseUrl, pointer.ManifestPath));
                    request.timeout = config.timeoutSeconds;
                    await SendAsync(request);

                    byte[]? bytes = request.responseCode == 200 ? request.downloadHandler.data : null;
                    if (bytes != null && ContentHash.Of(bytes) == pointer.ManifestSha256) return bytes;
                }
            }

            return null;
        }

        /// <summary>
        /// Brings one file to <paramref name="partPath"/>, whole and hashed, going on from what is there.
        /// </summary>
        /// <param name="progress">Told each change in the bytes on disk, also downwards when some are thrown away.</param>
        /// <returns>Null when the file is there; what went wrong otherwise.</returns>
        public async Task<string?> DownloadAsync(ContentPointer pointer, string platform, ContentFile file, string partPath, Action<long> progress)
        {
            string problem = "No address to download from.";

            for (int attempt = 0; attempt < Attempts; attempt++)
            {
                if (attempt > 0) await Task.Delay(Backoff(attempt - 1));

                foreach (string baseUrl in pointer.BaseUrls)
                {
                    long had = SizeOf(partPath);
                    if (had > file.Size)
                    {
                        Discard(partPath, had, progress);
                        had = 0;
                    }

                    if (had < file.Size)
                    {
                        (string? error, bool disk) = await FetchAsync(Join(baseUrl, ContentPaths.File(platform, file.Sha256)), partPath, had, progress);

                        // 盘满了再试也没用 / A full disk is not going to empty itself between attempts.
                        if (disk) return error;

                        if (SizeOf(partPath) != file.Size)
                        {
                            problem = error ?? "The download ended early.";
                            continue;
                        }
                    }

                    if (await HashAsync(partPath) == file.Sha256) return null;

                    // 坏了就从头 / Whole, but not the file its name says: nothing of it can be kept.
                    problem = "The file was damaged on the way.";
                    Discard(partPath, SizeOf(partPath), progress);
                }
            }

            return problem;
        }

        // -------------------------------------------------------------------- steps

        private async Task<(string? Error, bool Disk)> FetchAsync(string url, string partPath, long had, Action<long> progress)
        {
            var handler = new PartialFileHandler(partPath, had, progress);
            using var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET) { downloadHandler = handler };
            handler.Request = request;
            if (had > 0) request.SetRequestHeader("Range", "bytes=" + had + "-");

            try
            {
                UnityWebRequestAsyncOperation sent = request.SendWebRequest();
                bool stalled = false;

                while (!sent.isDone)
                {
                    if (!stalled && unchecked(Environment.TickCount - handler.LastActivity) > StallSeconds * 1000)
                    {
                        stalled = true;
                        request.Abort();
                    }

                    await Task.Yield();
                }

                handler.Close();

                if (handler.DiskError != null) return (handler.DiskError, true);
                if (stalled) return ("The connection stopped answering.", false);
                if (request.responseCode >= 400) return ("HTTP " + request.responseCode, false);
                return (request.result == UnityWebRequest.Result.Success ? null : request.error, false);
            }
            finally
            {
                handler.Close();
            }
        }

        private static async Task SendAsync(UnityWebRequest request)
        {
            UnityWebRequestAsyncOperation sent = request.SendWebRequest();
            while (!sent.isDone) await Task.Yield();
        }

        /// <summary>Off the main thread: a few megabytes hash for longer than a frame lasts.</summary>
        public static Task<string> HashAsync(string path) => Task.Run(() =>
        {
            using FileStream stream = File.OpenRead(path);
            return ContentHash.Of(stream);
        });

        /// <summary>An address relative to this server ("/content/"), or one of its own, joined to a path.</summary>
        internal string Join(string baseUrl, string path)
        {
            string root = baseUrl.IndexOf("://", StringComparison.Ordinal) >= 0 ? baseUrl : config.baseUrl + "/" + baseUrl.TrimStart('/');
            return root.TrimEnd('/') + "/" + path;
        }

        private TimeSpan Backoff(int attempt) => RetryPolicy.Delay(attempt, config.retryBaseDelaySeconds, 0.5);

        private static long SizeOf(string path)
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : 0;
        }

        private static void Discard(string path, long had, Action<long> progress)
        {
            File.Delete(path);
            progress(-had);
        }
    }
}
