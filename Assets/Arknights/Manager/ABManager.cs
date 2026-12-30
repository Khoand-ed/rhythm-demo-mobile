using System.Collections.Generic;
using System.IO;
using Promuse.Contracts.Content;
using Tools;
using UnityEngine;

namespace Manager {
    public class ABManager : Single<ABManager> {
        /// <summary>
        /// 加载过并且未卸载的AB包
        /// </summary>
        private Dictionary<string, AssetBundle> loadedDic = new Dictionary<string, AssetBundle>();

        /// <summary>
        /// 开局先清掉残留的AB包 / Drops any AssetBundle the native side is still holding.
        ///
        /// 域重载只清C#不清native / A domain reload - entering Play Mode, or any script recompile -
        /// resets this manager's dictionary, but AssetBundles live on the native side and survive it. The
        /// next LoadFromFile then fails with "another AssetBundle with the same files is already loaded"
        /// and returns null.
        ///
        /// 在这里卸是安全的 / Unloading everything here is safe precisely because it runs the
        /// moment this manager is constructed, when it knows about nothing: whatever is loaded
        /// natively is by definition orphaned. Passing false keeps the objects those bundles
        /// handed out alive, so anything already instantiated is untouched. In a player build
        /// nothing is loaded at this point and it is a no-op.
        /// </summary>
        protected override void Initialization() {
            AssetBundle.UnloadAllAssetBundles(false);
        }

        /// <summary>
        /// 加载AB包 / Opens a bundle, and before it every bundle it needs. Null when this device's release has
        /// no such bundle, without a word: the caller falls back to Resources, or says what it is missing.
        ///
        /// 名字先归一 / Names are put in <see cref="ContentNames"/>' form first. Callers write
        /// "Audio/Music/Home" while a release names every bundle in lower case; keyed as written, one bundle
        /// reached both ways would be opened twice, and the second open fails.
        /// </summary>
        public AssetBundle LoadAssetBundle(string abName) {
            if (string.IsNullOrWhiteSpace(abName)) return null;
            abName = ContentNames.Normalize(abName).TrimEnd('/');

            ContentIndex index = ContentIndex.Current;
            if (index == null || index.PathOf(abName) == null) return null;

            // 清单给的是全部依赖 / The manifest lists all of them, however far down, so nothing recurses here
            // and two bundles that need each other are no trouble.
            foreach (string dependency in index.DependenciesOf(abName)) {
                if (Open(index, dependency) == null) {
                    Debug.LogError($"[ABManager] 依赖加载失败 / '{abName}' needs '{dependency}', which could not be loaded.");
                }
            }

            return Open(index, abName);
        }

        /// <summary>One bundle's file. A failure is not remembered: it may well open the next time.</summary>
        private AssetBundle Open(ContentIndex index, string abName) {
            if (loadedDic.TryGetValue(abName, out AssetBundle ab)) return ab;

            string path = index.PathOf(abName);
            if (!File.Exists(path)) {
                Debug.LogError($"[ABManager] '{abName}' is in the content manifest, but its file is not here: {path}");
                return null;
            }

            ab = AssetBundle.LoadFromFile(path);
            if (ab != null) loadedDic.Add(abName, ab);
            return ab;
        }


        /// <summary>
        /// 卸载AB包
        /// </summary>
        public void UnloadAssetBundle(string abName, bool unloadAllObjects = false) {
            if (string.IsNullOrWhiteSpace(abName)) return;
            abName = ContentNames.Normalize(abName).TrimEnd('/');

            //是否加载了
            AssetBundle ab = null;
            if (loadedDic.TryGetValue(abName, out ab)) {
                //卸载
                ab.Unload(unloadAllObjects);
                //将其从字典中移除
                loadedDic.Remove(abName);
                // Debug.Log("卸载了：" + abName);
            }
        }

        /// <summary>
        /// 包里有没有 / Whether that bundle is on the device and holds that asset. Opens the bundle to look
        /// and closes it again, unless it was open already; nothing in it is loaded.
        /// </summary>
        public bool Contains(string abName, string assetName) {
            if (string.IsNullOrWhiteSpace(abName) || string.IsNullOrEmpty(assetName)) return false;

            bool wasOpen = loadedDic.ContainsKey(ContentNames.Normalize(abName).TrimEnd('/'));
            AssetBundle ab = LoadAssetBundle(abName);
            if (ab == null) return false;

            bool found = ab.Contains(assetName);
            if (!wasOpen) UnloadAssetBundle(abName);
            return found;
        }

        /// <summary>
        /// 卸载全部的AB包
        /// </summary>
        /// <param name="unloadAllObjects"></param>
        public void UnloadAll(bool unloadAllObjects = false) {
            //遍历字典的值
            foreach (AssetBundle assetbundle in loadedDic.Values) {
                assetbundle.Unload(unloadAllObjects);
            }
            //清空字典，不清空的的情况下，键值对还存在，只不过是值为null
            loadedDic.Clear();
        }


        /// <summary>
        /// 从指定的AB包中加载指定名字的资源 T为资源类型
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="assetName"></param>
        /// <param name="abName"></param>
        /// <returns></returns>
        public T LoadAsset<T>(string assetName, string abName)
            where T : Object {
            //先获取AB包, 利用加载AB包的方法获取AB包，即使之前加载过，方法内部判断了不会重复的加载
            AssetBundle ab = LoadAssetBundle(abName);
            if (ab != null && ab.Contains(assetName)) {
                //从AB包中获取资源
                T asset = ab.LoadAsset<T>(assetName);
                return asset;
            }
            //复用非泛型方法
            //Object asset = LoadAsset(assetName, abName, typeof(T));
            //return asset as T;
            return default(T);
        }


        public Object LoadAsset(string assetName, string abName, System.Type type) {
            //先获取AB包
            AssetBundle ab = LoadAssetBundle(abName);
            if (ab != null) {
                //从ab包中获取资源
                Object asset = ab.LoadAsset(assetName, type);
                return asset;
            }
            return null;
        }
    }
}