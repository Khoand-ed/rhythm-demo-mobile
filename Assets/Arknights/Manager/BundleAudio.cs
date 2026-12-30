using System.Collections;
using Tools;
using UnityEngine;

namespace Manager {
    /// <summary>
    /// 一首歌的音频 / One song's audio out of its bundle: loaded, decoded, and let go of when the song is
    /// over, so what is in memory is the song being played and not every song there is.
    ///
    /// 先等它 / <see cref="Load"/> ends in Ready or Failed, never in between. A clip handed to
    /// PlayScheduled before its samples are decoded starts late, while the notes and the server's replay
    /// follow the clock: wait for <see cref="Settled"/> before the song is scheduled.
    ///
    /// 名字, 不是谱面 / Takes the names as text, because the chart lives in an assembly this one cannot see.
    /// </summary>
    public sealed class BundleAudio {
        public enum LoadState { Waiting, Loading, Ready, Failed, Released }

        private readonly string bundle;
        private readonly string asset;

        // 工程里的不能卸 / True for a clip that came out of a built bundle. One the Editor's simulation took
        // from the project is the project's own asset, and is not ours to unload.
        private bool fromBundle;

        public BundleAudio(string bundle, string asset) {
            this.bundle = bundle;
            this.asset = asset;
        }

        public LoadState State { get; private set; } = LoadState.Waiting;

        /// <summary>The decoded clip once <see cref="State"/> is Ready; null before that and after a release.</summary>
        public AudioClip Clip { get; private set; }

        /// <summary>Why it failed, for the log. Null otherwise.</summary>
        public string Error { get; private set; }

        /// <summary>Nothing more is coming: the song can start, or it never will.</summary>
        public bool Settled => State != LoadState.Waiting && State != LoadState.Loading;

        /// <summary>Run it as a coroutine, once.</summary>
        public IEnumerator Load() {
            if (State != LoadState.Waiting) yield break;
            State = LoadState.Loading;

            if (string.IsNullOrEmpty(bundle) || string.IsNullOrEmpty(asset)) {
                Fail("the chart names no audio");
                yield break;
            }

            AudioClip clip = null;
#if UNITY_EDITOR
            clip = BundleSimulation.Load<AudioClip>(bundle, asset);
#endif
            if (clip == null) {
                AssetBundle opened = ABManager.Inst().LoadAssetBundle(bundle);
                if (opened == null) {
                    Fail("its bundle is missing or could not be opened");
                    yield break;
                }

                fromBundle = true;

                AssetBundleRequest request = opened.LoadAssetAsync<AudioClip>(asset);
                yield return request;

                // 等的时候已经走了 / Left while it was loading: Release has closed the bundle already.
                if (State == LoadState.Released) yield break;

                clip = request.asset as AudioClip;
                if (clip == null) {
                    Fail("no such clip in its bundle");
                    yield break;
                }
            }

            if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            while (clip.loadState == AudioDataLoadState.Loading) {
                yield return null;
                if (State == LoadState.Released) yield break;
            }

            if (clip.loadState != AudioDataLoadState.Loaded) {
                Fail("its samples could not be decoded");
                yield break;
            }

            Clip = clip;
            State = LoadState.Ready;
        }

        /// <summary>
        /// 放掉 / Lets the audio go, loaded or still loading. Take the clip off its AudioSource first: it is
        /// destroyed with the bundle. Safe to call twice.
        /// </summary>
        public void Release() {
            if (State == LoadState.Released) return;

            State = LoadState.Released;
            Clip = null;
            CloseBundle();
        }

        private void Fail(string reason) {
            Error = $"'{asset}' in '{bundle}': {reason}";
            State = LoadState.Failed;
            CloseBundle();
        }

        private void CloseBundle() {
            if (!fromBundle) return;

            fromBundle = false;
            ABManager.Inst().UnloadAssetBundle(bundle, true);
        }
    }
}
