#nullable enable

using System;
using System.IO;
using UnityEngine.Networking;

namespace Promuse.Net
{
    /// <summary>
    /// 接着下 / Writes a download to disk as it arrives, going on from the bytes an earlier attempt left.
    ///
    /// 看答的是什么 / What the server answered decides where the bytes go: 206 with the range asked for is the
    /// rest of the file; 200 is the whole of it from the start, from a server that does not do ranges, and
    /// is written over what was there. Appended blindly - what Unity's own DownloadHandlerFile does - it
    /// would make a file of the right beginning and the wrong everything else. An error's body is written
    /// nowhere.
    /// </summary>
    internal sealed class PartialFileHandler : DownloadHandlerScript
    {
        private readonly string path;
        private readonly long had;
        private readonly Action<long> progress;
        private FileStream? stream;

        /// <param name="had">Bytes of the file already on disk, which the request asked to go on from.</param>
        /// <param name="progress">Called with each change in how much of the file is there; negative when it starts over.</param>
        public PartialFileHandler(string path, long had, Action<long> progress) : base(new byte[128 * 1024])
        {
            this.path = path;
            this.had = had;
            this.progress = progress;
        }

        /// <summary>The request this answers, for its status. Set before it is sent.</summary>
        public UnityWebRequest? Request { get; set; }

        /// <summary>The disk refused: full, most likely. Null otherwise.</summary>
        public string? DiskError { get; private set; }

        /// <summary>When bytes last arrived, by <see cref="Environment.TickCount"/>.</summary>
        public int LastActivity { get; private set; } = Environment.TickCount;

        protected override bool ReceiveData(byte[] data, int dataLength)
        {
            LastActivity = Environment.TickCount;

            try
            {
                if (stream == null && !Open()) return false;

                stream!.Write(data, 0, dataLength);
                progress(dataLength);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                DiskError = e.Message;
                return false;
            }
        }

        private bool Open()
        {
            long status = Request?.responseCode ?? 0;

            if (status == 206 && ContinuesFrom(Request!.GetResponseHeader("Content-Range"), had))
            {
                stream = new FileStream(path, FileMode.Append, FileAccess.Write);
                return true;
            }

            if (status != 200) return false;

            if (had > 0) progress(-had);
            stream = new FileStream(path, FileMode.Create, FileAccess.Write);
            return true;
        }

        /// <summary>"bytes 1000-1999/2000" goes on from 1000.</summary>
        internal static bool ContinuesFrom(string? contentRange, long from) =>
            contentRange != null && contentRange.Trim().StartsWith("bytes " + from + "-", StringComparison.OrdinalIgnoreCase);

        /// <summary>Lets go of the file. Before anything reads it, and whether or not the request worked.</summary>
        public void Close()
        {
            try
            {
                stream?.Dispose();
            }
            catch (IOException e)
            {
                DiskError ??= e.Message;
            }

            stream = null;
        }
    }
}
