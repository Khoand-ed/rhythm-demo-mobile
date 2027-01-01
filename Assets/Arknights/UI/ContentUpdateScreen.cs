using System.Globalization;
using System.Threading.Tasks;
using Manager;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UI {
    /// <summary>
    /// 更新画面 / What the player sees before the title: checking for an update, downloading one, and the
    /// questions on the way.
    ///
    /// 不是 UIBase / Not a UIBase, and not under Prefab/UI: UIManager, its canvas and its camera do not exist
    /// yet, and nothing here may load a bundle - bundles are what is being replaced. It is a canvas of its
    /// own, loaded straight from Resources, with an event system of its own when the scene has none.
    ///
    /// 节点由 Arknights/Content/Build Update Screen 生成 / The prefab is built by ContentUpdateScreenSetup.
    /// </summary>
    public class ContentUpdateScreen : MonoBehaviour, IContentUpdateView {
        public const string ResourcePath = "Prefab/Boot/ContentUpdateScreen";

        [Header("节点 / Wired by Arknights/Content/Build Update Screen")]
        public TextMeshProUGUI status;
        public TextMeshProUGUI detail;
        public TextMeshProUGUI percent;
        public GameObject bar;
        public RectTransform barFill;

        [Header("提问 / The one question at a time")]
        public GameObject dialog;
        public TextMeshProUGUI dialogText;
        public Button dialogButton;
        public TextMeshProUGUI dialogLabel;

        [Header("返回键 / Quit game?, over anything else")]
        public GameObject quit;
        public Button quitYes;
        public Button quitNo;

        private TaskCompletionSource<bool> answer;

        // 网速 / Bytes and time at the start of the second being measured, and the last second's speed.
        private long sampleBytes;
        private float sampleTime = -1f;
        private double speed;

        /// <summary>The screen, or null when the build has no prefab for it.</summary>
        public static ContentUpdateScreen Open() {
            GameObject prefab = Resources.Load<GameObject>(ResourcePath);
            return prefab != null ? Instantiate(prefab).GetComponent<ContentUpdateScreen>() : null;
        }

        private void Awake() {
            if (EventSystem.current == null) {
                gameObject.AddComponent<EventSystem>();
                gameObject.AddComponent<StandaloneInputModule>();
            }

            dialogButton.onClick.AddListener(Answer);
            quitYes.onClick.AddListener(Leave);
            quitNo.onClick.AddListener(() => quit.SetActive(false));

            dialog.SetActive(false);
            quit.SetActive(false);
            Checking();
        }

        private void Update() {
            // 安卓返回键 / Back asks before leaving, and pressed again takes the question away.
            if (Input.GetKeyDown(KeyCode.Escape)) quit.SetActive(!quit.activeSelf);
        }

        // -------------------------------------------------------------- the updater's side

        public void Checking() {
            status.text = "Checking for updates...";
            detail.text = "";
            percent.text = "";
            bar.SetActive(false);
            sampleTime = -1f;
        }

        public void Progress(long done, long total, int files, int filesTotal) {
            float now = Time.realtimeSinceStartup;
            if (sampleTime < 0f) {
                sampleTime = now;
                sampleBytes = done;
                speed = 0;
            } else if (now - sampleTime >= 1f) {
                speed = System.Math.Max(0, (done - sampleBytes) / (now - sampleTime));
                sampleTime = now;
                sampleBytes = done;
            }

            float share = total > 0 ? Mathf.Clamp01((float)((double)done / total)) : 1f;

            bar.SetActive(true);
            barFill.anchorMax = new Vector2(share, 1f);
            percent.text = Mathf.FloorToInt(share * 100f) + "%";
            status.text = done >= total ? "Verifying..." : "Downloading game data";
            detail.text = Detail(done, total, files, filesTotal, speed);
        }

        public static string Detail(long done, long total, int files, int filesTotal, double bytesPerSecond) {
            string text = $"{ContentUpdater.Megabytes(done)} / {ContentUpdater.Megabytes(total)}   {files}/{filesTotal} files";
            return bytesPerSecond > 0
                ? text + "   " + (bytesPerSecond / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB/s"
                : text;
        }

        public Task ConfirmAsync(long bytes) =>
            Ask($"An update of {ContentUpdater.Megabytes(bytes)} is needed, and you are on mobile data. Download it now?", "Download");

        public Task RetryAsync(string message) => Ask(message, "Retry");

        public Task StopAsync(string message) {
            // 没有答案 / The one button leaves the game, and nothing answers the updater: there is no going on.
            Ask(message, "Quit");
            answer = null;
            return new TaskCompletionSource<bool>().Task;
        }

        // ----------------------------------------------------------------------- steps

        private Task Ask(string message, string label) {
            dialogText.text = message;
            dialogLabel.text = label;
            dialog.SetActive(true);
            answer = new TaskCompletionSource<bool>();
            return answer.Task;
        }

        private void Answer() {
            if (answer == null) {
                Leave();
                return;
            }

            dialog.SetActive(false);
            TaskCompletionSource<bool> asked = answer;
            answer = null;
            asked.SetResult(true);
        }

        private static void Leave() {
#if UNITY_EDITOR
            Debug.Log("[ContentUpdateScreen] Quit chosen. A build quits here; the Editor keeps playing.");
#else
            Application.Quit();
#endif
        }
    }
}
