using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace UI.Sub {
    public class CommonDialogUI : UIBase {

        public Image blur;

        public GameObject blackGround;
        public GameObject whiteGround;

        public Text message;

        public GameObject mode_One;
        public GameObject mode_Two;
        
        public Button mode_One_back;
        
        public Button mode_Two_enter;
        public Button mode_Two_back;

        private GroundType type;
        private Mode mode;
        
        /// <summary>Back is the dialog's own back button (the cross), in whichever mode it is open.</summary>
        public override Button ExitButton() => GetBackButton();

        public override void Show() {
            base.Show();

            // 上一个还在淡出时又打开 / Opened again while the last one is still fading out: that fade's
            // end would switch off the buttons and background this one is about to set.
            canvasGroup.DOKill();

            Material blurryShader = blur.material;
            blurryShader.SetFloat("_Size",0);
            float value = 0;
            DOTween.To(() => value,v => value = v,160,0.5f).OnUpdate(() => blurryShader.SetFloat("_Size", value));
            
            canvasGroup.alpha = 0;
            canvasGroup.DOFade(1,0.3f).OnComplete(() => {
                mode_One_back.onClick.AddListener(() => UIManager.Inst().Hide(Name));
                mode_Two_back.onClick.AddListener(() => UIManager.Inst().Hide(Name));
                mode_Two_enter.onClick.AddListener(() => UIManager.Inst().Hide(Name));
            });
        }

        public override void Hide(bool destroy = false) {
            mode_One_back.onClick.RemoveAllListeners();
            mode_Two_back.onClick.RemoveAllListeners();
            mode_Two_enter.onClick.RemoveAllListeners();
            Material blurryShader = blur.material;
            float value = blurryShader.GetFloat("_Size");
            DOTween.To(() => value,v => value = v,0,0.2f).OnUpdate(() => blurryShader.SetFloat("_Size", value));
            canvasGroup.DOFade(0,0.2f).OnComplete(() => {
                blackGround.SetActive(false);
                whiteGround.SetActive(false);
                mode_Two.SetActive(false);
                mode_One.SetActive(false);
                base.Hide(destroy);
            });
        }

        public static CommonDialogUI Message(GroundType type,string message) {
            CommonDialogUI ui = Open(message);
            if (ui == null) return null;
            ui.Initialization(type, Mode.ONE, message);
            return ui;
        }

        public static CommonDialogUI Message(GroundType type,string message, UnityAction enterMethod) {
            CommonDialogUI ui = Open(message);
            if (ui == null) return null;
            ui.Initialization(type, Mode.TWO, message);
            ui.mode_Two_enter.onClick.AddListener(enterMethod);
            return ui;
        }

        /// <summary>
        /// 对话框预制体缺失时不要直接空引用, 把原本要显示的内容打到控制台
        /// When the dialog prefab is missing, UIManager.Show returns null. Report the message
        /// that would have been shown instead of throwing, so the caller can keep going.
        /// </summary>
        private static CommonDialogUI Open(string message) {
            CommonDialogUI ui = UIManager.Inst().Show("CommonDialogUI") as CommonDialogUI;
            if (ui == null) {
                Debug.LogError($"[CommonDialogUI] 无法显示对话框 / Cannot show dialog - the " +
                               $"'CommonDialogUI' prefab is missing. Message was: {message}");
            }
            return ui;
        }

        private void Initialization(GroundType type, Mode mode, string message) {
            // 上一条的按钮不留给这一条 / There is one dialog, and a message can come while another is up. What the
            // buttons did for that one - quit the game, say - must not happen on this one's OK. Show adds the
            // closing itself once the fade is over, and the caller adds the rest after this.
            mode_One_back.onClick.RemoveAllListeners();
            mode_Two_back.onClick.RemoveAllListeners();
            mode_Two_enter.onClick.RemoveAllListeners();

            this.type = type;
            this.mode = mode;
            this.message.color = GetText();
            this.message.text = message;

            // 只留这一种 / Exactly this mode's buttons and this background. Switching on only the one
            // wanted left the other as the prefab or the last dialog had it: mode_One is on in the
            // prefab, so the first two-button dialog of a session showed three buttons - two ticks
            // and a cross.
            whiteGround.SetActive(type == GroundType.WHITE);
            blackGround.SetActive(type == GroundType.BLACK);
            mode_One.SetActive(mode == Mode.ONE);
            mode_Two.SetActive(mode == Mode.TWO);
        }

        public void AddBackListener(UnityAction method) {
            GetBackButton().onClick.AddListener(method);
        }

        private GameObject GetGround() {
            return type == GroundType.WHITE ? whiteGround : blackGround;
        }

        private Color GetText() {
            return type == GroundType.WHITE ? Color.black : Color.white;
        }

        private GameObject GetMode() {
            return mode == Mode.ONE ? mode_One : mode_Two;
        }

        private Button GetBackButton() {
            return mode == Mode.ONE ? mode_One_back : mode_Two_back;
        }

        private Button GetEnterButton() {
            return mode == Mode.TWO ? mode_Two_enter : null;
        }

        public enum GroundType {
            WHITE,
            BLACK
        }

        public enum Mode {
            ONE,
            TWO
        }
    }
}