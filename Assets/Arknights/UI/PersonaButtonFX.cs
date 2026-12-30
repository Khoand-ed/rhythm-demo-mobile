using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UI {
    /// <summary>
    /// Modern Atlus (Metaphor: ReFantazio x Persona 5) kinetic hover/press feedback for UI commands & icons.
    /// Pure visual UI/UX only: zero Update() loop (0 B/frame GC), never modifies layout in Edit Mode.
    /// Features: snap-overshoot scale, kinetic offset kick, rapid paint-splash sweep, stark text inversion,
    /// and Atlus "Dynamic Nesting" independent icon/chevron pop.
    /// </summary>
    [DisallowMultipleComponent]
    public class PersonaButtonFX : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler {

        [Header("Snap & 3D Overshoot Motion")]
        public float hoverScale = 1.04f;
        public float pressScale = 0.96f;
        public Vector2 hoverOffset = new Vector2(-6f, 4f);
        public float hoverLiftZ = 0f;
        public float hoverTiltZ = 0f;
        public float duration = 0.12f;

        [Header("Paint-Slash Highlight")]
        public Graphic highlightOverlay;
        [Range(0f, 1f)]
        public float highlightAlpha = 1f;

        [Header("Text / Label Inversion (White -> Black on Crimson Splash)")]
        public Graphic tintTarget;
        public Color normalTint = Color.white;
        public Color hoverTint = new Color(0.027f, 0.031f, 0.047f, 1f);
        public bool useTintShift;

        [Header("Dynamic Nesting (Chevron / Icon Detach Pop)")]
        public Graphic chevronTarget;
        public Color chevronNormalColor = Color.white;
        public Color chevronHoverColor = new Color(0.027f, 0.031f, 0.047f, 1f);
        public RectTransform iconPopTarget;
        public float iconHoverScale = 1.22f;

        private RectTransform rect;
        private Vector3 baseAnchoredPos3D;
        private Vector3 baseScale;
        private Vector3 baseEuler;
        private Vector3 baseIconScale;
        private bool captured;
        private bool hovered;
        private bool pressed;

        private void Awake() {
            CaptureBase();
            ApplyOverlayImmediate(0f, 0.08f);
        }

        private void OnEnable() {
            CaptureBase();
            hovered = false;
            pressed = false;
            RestoreImmediate();
        }

        private void OnDisable() {
            KillTweens();
            hovered = false;
            pressed = false;
            RestoreImmediate();
        }

        private void OnDestroy() {
            KillTweens();
        }

        public void OnPointerEnter(PointerEventData eventData) {
            if (!IsInteractable()) return;
            CaptureBase();
            hovered = true;
            AnimateState();
        }

        public void OnPointerExit(PointerEventData eventData) {
            hovered = false;
            pressed = false;
            AnimateState();
        }

        public void OnPointerDown(PointerEventData eventData) {
            if (!IsInteractable()) return;
            CaptureBase();
            pressed = true;
            AnimateState();
        }

        public void OnPointerUp(PointerEventData eventData) {
            pressed = false;
            AnimateState();
        }

        private bool IsInteractable() {
            Selectable sel = GetComponent<Selectable>();
            return sel == null || sel.IsInteractable();
        }

        private void CaptureBase() {
            if (captured) return;
            rect = transform as RectTransform;
            if (rect == null) return;
            baseAnchoredPos3D = rect.anchoredPosition3D;
            baseScale = rect.localScale;
            baseEuler = rect.localEulerAngles;
            baseIconScale = iconPopTarget != null ? iconPopTarget.localScale : Vector3.one;
            captured = true;
        }

        private void AnimateState() {
            if (!captured || rect == null) return;
            KillTweens();

            bool active = hovered || pressed;
            float targetScale = pressed ? pressScale : (hovered ? hoverScale : 1f);
            Vector3 targetPos3D = active
                ? baseAnchoredPos3D + new Vector3(hoverOffset.x, hoverOffset.y, pressed ? hoverLiftZ * 0.25f : hoverLiftZ)
                : baseAnchoredPos3D;
            Vector3 targetEuler = active
                ? new Vector3(baseEuler.x, baseEuler.y, baseEuler.z + hoverTiltZ)
                : baseEuler;

            float d = pressed ? duration * 0.6f : duration;
            Ease scaleEase = pressed ? Ease.OutQuad : (active ? Ease.OutBack : Ease.OutCubic);

            rect.DOScale(baseScale * targetScale, d).SetEase(scaleEase, 1.8f).SetUpdate(true).SetId(this);
            rect.DOAnchorPos3D(targetPos3D, d).SetEase(Ease.OutExpo).SetUpdate(true).SetId(this);
            rect.DOLocalRotate(targetEuler, d).SetEase(Ease.OutExpo).SetUpdate(true).SetId(this);

            if (highlightOverlay != null) {
                highlightOverlay.DOFade(active ? highlightAlpha : 0f, d).SetEase(Ease.OutExpo).SetUpdate(true).SetId(this);
                RectTransform hr = highlightOverlay.rectTransform;
                hr.DOScaleX(active ? 1f : 0.08f, d).SetEase(Ease.OutExpo).SetUpdate(true).SetId(this);
            }

            if (useTintShift && tintTarget != null) {
                tintTarget.DOColor(active ? hoverTint : normalTint, d * 0.75f).SetEase(Ease.OutCubic).SetUpdate(true).SetId(this);
            }

            if (chevronTarget != null) {
                chevronTarget.DOColor(active ? chevronHoverColor : chevronNormalColor, d * 0.75f).SetEase(Ease.OutCubic).SetUpdate(true).SetId(this);
            }

            if (iconPopTarget != null) {
                float iScale = pressed ? 0.92f : (hovered ? iconHoverScale : 1f);
                iconPopTarget.DOScale(baseIconScale * iScale, d).SetEase(scaleEase, 2.0f).SetUpdate(true).SetId(this);
            }
        }

        private void RestoreImmediate() {
            if (!captured || rect == null) return;
            rect.anchoredPosition3D = baseAnchoredPos3D;
            rect.localScale = baseScale;
            rect.localEulerAngles = baseEuler;
            ApplyOverlayImmediate(0f, 0.08f);
            if (useTintShift && tintTarget != null) {
                tintTarget.color = normalTint;
            }
            if (chevronTarget != null) {
                chevronTarget.color = chevronNormalColor;
            }
            if (iconPopTarget != null) {
                iconPopTarget.localScale = baseIconScale;
            }
        }

        private void ApplyOverlayImmediate(float alpha, float scaleX) {
            if (highlightOverlay == null) return;
            Color c = highlightOverlay.color;
            c.a = alpha;
            highlightOverlay.color = c;
            Vector3 s = highlightOverlay.rectTransform.localScale;
            s.x = scaleX;
            highlightOverlay.rectTransform.localScale = s;
        }

        private void KillTweens() {
            DOTween.Kill(this);
        }
    }
}
