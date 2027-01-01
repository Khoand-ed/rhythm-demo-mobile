#nullable enable

using System;
using UnityEngine;

namespace Promuse.Net
{
    /// <summary>
    /// 这个包是用什么代码打的 / What this APK was built from. Written into Resources as it is built
    /// (BuildInfoWriter, in the Editor) and never tracked: it is only true of one build.
    ///
    /// The code hash is what a content release has to match: a bundle loads only in the code it was built
    /// against, so the game asks the server for the release of its own hash and no other.
    /// </summary>
    [Serializable]
    public sealed class BuildInfo
    {
        public const string ResourceName = "BuildInfo";

        public string codeHash = "";
        public string unityVersion = "";

        /// <summary>The build's, or null in the Editor and in a player made without it.</summary>
        public static BuildInfo? Load()
        {
            TextAsset? asset = Resources.Load<TextAsset>(ResourceName);
            return asset == null ? null : Parse(asset.text);
        }

        public static BuildInfo? Parse(string json)
        {
            try
            {
                BuildInfo? info = JsonUtility.FromJson<BuildInfo>(json);
                return info != null && Promuse.Contracts.Content.ContentHash.IsHash(info.codeHash) ? info : null;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }
}
