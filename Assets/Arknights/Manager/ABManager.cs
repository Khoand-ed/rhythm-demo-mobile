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
        /// 单一的总包
        /// </summary>
        private AssetBundle single;

        /// <summary>
        /// 总的构建清单
        /// </summary>
        private AssetBundleManifest manifest;

        /// <summary>
        /// ab包的路径
        /// </summary>
        private string abPath = "";

        public string ABPath {
            get {
                if (abPath == "") {
                    #if UNITY_STANDALONE_WIN
                    abPath = Application.streamingAssetsPath + "/";
                    #elif UNITY_ANDROID || UNITY_IOS
                    abPath = Application.persistentDataPath + "/";
                    #endif
                }
                return abPath;
            }
        }

        /// <summary>
        /// 总的AB包的名字
        /// </summary>
        public string SingleABName {
            get {
                //可能平台不同，总的AB包的名字可能不同
#if UNITY_STANDALONE_WIN
                return "Win";
#elif UNITY_ANDROID
                return "Android";
#elif UNITY_IOS
                return "IOS";
#else
                // 编辑器里只是没有AB包 / An Editor set to any other target - the Linux one the EditMode
                // tests run in on CI, a Mac - simply has no bundles, and Asset.Load falls back to
                // Resources. Logged as an error there, it failed every test that loaded an asset.
                // Only a player built for a platform nobody named is a mistake worth an error.
#if !UNITY_EDITOR
                Debug.LogError("未指定该平台的名字");
#endif
                return "";
#endif
            }
        }

        /// <summary>
        /// 开局先清掉残留的AB包 / Drops any AssetBundle the native side is still holding.
        ///
        /// 域重载只清C#不清native / A domain reload - entering Play Mode, or any script recompile -
        /// resets this manager's dictionary and its <see cref="single"/> field, but AssetBundles
        /// live on the native side and survive it. The next LoadFromFile then fails with
        /// "another AssetBundle with the same files is already loaded", returns null, and the
        /// callers below dereference it. That is the NullReferenceException at LoadAssetBundle,
        /// and it shows up as the whole front-end failing to boot.
        ///
        /// 在这里卸是安全的 / Unloading everything here is safe precisely because it runs the
        /// moment this manager is constructed, when it knows about nothing: whatever is loaded
        /// natively is by definition orphaned. Passing false keeps the objects those bundles
        /// handed out alive, so anything already instantiated is untouched. In a player build
        /// nothing is loaded at this point and it is a no-op.
        ///
        /// 找不回来所以只能卸 / Reusing the orphan instead of unloading it is not an option:
        /// AssetBundle.name on the manifest bundle is the empty string, so there is nothing to
        /// match it by.
        /// </summary>
        protected override void Initialization() {
            AssetBundle.UnloadAllAssetBundles(false);
        }

        /// <summary>
        /// 加载AB包
        ///
        /// 名字先归一 / Names are put in <see cref="ContentNames"/>' form first. Callers write
        /// "Audio/Music/Home" while Unity names every bundle, and every dependency it reports, in
        /// lower case. Keyed as written, a bundle reached both ways was opened twice, and the second
        /// open fails.
        /// </summary>
        /// <returns></returns>
        public AssetBundle LoadAssetBundle(string abName) {
            if (string.IsNullOrWhiteSpace(abName)) return null;
            abName = ContentNames.Normalize(abName).TrimEnd('/');

            //要加载依赖项，要先获取依赖，要获取依赖，先加载到总的构建清单

            //先判断总包是否加载过
            if (single == null) {
                // 没有总包名就没有AB包 / No bundle name for this target, no bundles: the caller falls back.
                if (string.IsNullOrEmpty(SingleABName)) return null;

                if (!File.Exists(ABPath + SingleABName)) {
                    Debug.LogWarning($"未找到路径: {ABPath}{SingleABName}");
                    return null;
                }
                single = AssetBundle.LoadFromFile(ABPath + SingleABName);

                //文件在但加载失败, 说明同一个包还被native持有着
                //The file is there but the load failed, which means another copy of the same
                //bundle is still held natively. Say so instead of letting the next line throw a
                //NullReferenceException that explains nothing.
                if (single == null) {
                    Debug.LogError($"[ABManager] 无法加载总包 / Could not load the '{SingleABName}' " +
                                   $"bundle at {ABPath}{SingleABName} even though the file exists. " +
                                   "Another copy is still loaded natively - see Initialization().");
                    return null;
                }
            }

            //再判断构建清单是否加载过
            if (manifest == null) {
                //从总包里加载构建清单
                manifest = single.LoadAsset<AssetBundleManifest>("AssetBundleManifest");
                if (manifest == null) {
                    Debug.LogError($"[ABManager] 总包里没有清单 / '{SingleABName}' at {ABPath} holds no " +
                                   "AssetBundleManifest, so no bundle can be loaded from it.");
                    return null;
                }
            }

            //获取要加载AB包的依赖项
            string[] deps = manifest.GetAllDependencies(abName);
            //遍历数据加载依赖项
            for (int i = 0; i < deps.Length; i++) {
                string depABName = deps[i];
                //方法本身就是加载AB包的， 在调用本身就是加载另一个AB包
                //两个AB包相互依赖的情况下，递归会造成死循环
                //LoadAssetBundle(depABName);

                //判断是否加载过
                if (!loadedDic.ContainsKey(depABName)) {
                    // 失败的不记 / A failure is not remembered: a null kept here would stop every later
                    // attempt, and UnloadAll would throw on it.
                    AssetBundle depAB = AssetBundle.LoadFromFile(ABPath + depABName);
                    if (depAB == null) {
                        Debug.LogError($"[ABManager] 依赖加载失败 / '{abName}' needs '{depABName}', which could " +
                                       "not be loaded.");
                        continue;
                    }
                    loadedDic.Add(depABName, depAB);
                }
            }

            //是否加载过
            if (!loadedDic.TryGetValue(abName, out AssetBundle ab)) {
                //没找到， 未加载过，或加载过之后卸载了, 
                //需要重新加载
                //加载该ab包前，需要先加载它的依赖项
                if (File.Exists(ABPath + abName)) {
                    //依赖都加载完毕了
                    //在加载当前的AB包
                    ab = AssetBundle.LoadFromFile(ABPath + abName);
                    //Debug.Log("加载了 " + abName + " 包");
                    //将加载进来的AB包添加到字典中
                    if (ab != null) loadedDic.Add(abName, ab);
                }
            }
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