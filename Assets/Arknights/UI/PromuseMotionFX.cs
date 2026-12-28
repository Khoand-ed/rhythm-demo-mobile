using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace UI {
    /// <summary>
    /// Living Modern Atlus x Arknights ambient & entrance motion controller for LoginUI and HomeUI.
    /// Pure visual UI/UX only: zero heap allocations per frame (0 B/frame GC), never modifies prefab
    /// layout in Edit Mode, and never conflicts with HomeUI.lua.txt or LoginUI.cs tweens.
    /// </summary>
    [DisallowMultipleComponent]
    public class PromuseMotionFX : MonoBehaviour {

        [Serializable]
        public struct RotatorEntry {
            public RectTransform target;
            public float degreesPerSecond;
        }

        [Serializable]
        public struct PulseRingEntry {
            public RectTransform target;
            public Graphic graphic;
            public float minScale;
            public float maxScale;
            public float maxAlpha;
            public float period;
            public float phase;
        }

        [Serializable]
        public struct DrifterEntry {
            public RectTransform target;
            public Graphic graphic;
            public Vector2 startPos;
            public Vector2 travel;
            public float duration;
            public float phase;
            public float spinSpeed;
            public float maxAlpha;
        }

        [Serializable]
        public struct SheenEntry {
            public RectTransform target;
            public Graphic graphic;
            public float startX;
            public float endX;
            public float sweepDuration;
            public float interval;
            public float phase;
            public float peakAlpha;
        }

        [Serializable]
        public struct BreatherEntry {
            public Graphic graphic;
            public float minAlpha;
            public float maxAlpha;
            public float speed;
            public float phase;
        }

        [Serializable]
        public struct EntranceEntry {
            public RectTransform target;
            public Vector3 offsetFrom;
            public Vector3 scaleFrom;
            public float delay;
            public float duration;
            public bool useBackEase;
            public Graphic fadeTarget;
        }

        [Header("Continuous Gyroscope Rotators")]
        public RotatorEntry[] rotators = Array.Empty<RotatorEntry>();

        [Header("128 BPM Expanding Sonar Pulse Rings")]
        public PulseRingEntry[] pulseRings = Array.Empty<PulseRingEntry>();

        [Header("Floating Kinetic Shards Along Diagonal Seam")]
        public DrifterEntry[] drifters = Array.Empty<DrifterEntry>();

        [Header("Live Rhythmic Equalizer Bars (128 BPM Harmonic Wave)")]
        public RectTransform[] eqBars = Array.Empty<RectTransform>();
        public float eqMinScaleY = 0.14f;
        public float eqMaxScaleY = 1.0f;
        public float eqTempoBpm = 128f;

        [Header("Periodic Diagonal Specular Sheen Sweeps")]
        public SheenEntry[] sheenSweeps = Array.Empty<SheenEntry>();

        [Header("Subtle Telemetry Alpha Breathers")]
        public BreatherEntry[] breathers = Array.Empty<BreatherEntry>();

        [Header("Atlus Opening Entrance Choreography")]
        public EntranceEntry[] entrances = Array.Empty<EntranceEntry>();

        [Header("Interactive Mouse 3D Parallax (LoginUI Only — Never HomeUI move1/move2)")]
        public bool enablePointerParallax;
        public RectTransform bgParallaxTarget;
        public RectTransform fgTiltTarget;
        public Vector2 bgParallaxAmplitude = new Vector2(-20f, 12f);
        public Vector2 fgTiltDegrees = new Vector2(-2.2f, 3.8f);
        public float parallaxSmooth = 4.5f;

        private Vector3[] entranceBasePos;
        private Vector3[] entranceBaseScale;
        private float[] entranceBaseAlpha;
        private bool entranceCaptured;

        private Vector3 bgBasePos;
        private Quaternion fgBaseRot;
        private bool parallaxCaptured;
        private Vector2 pointerCurrent;
        private float elapsed;
        private UIBase screen;

        private void Awake() {
            screen = GetComponent<UIBase>();
            CaptureBases();
        }

        private void OnEnable() {
            CaptureBases();
            PlayEntrances();
        }

        private void OnDisable() {
            DOTween.Kill(this);
            RestoreBases();
        }

        private void OnDestroy() {
            DOTween.Kill(this);
        }

        private void CaptureBases() {
            if (!entranceCaptured && entrances != null && entrances.Length > 0) {
                int n = entrances.Length;
                entranceBasePos = new Vector3[n];
                entranceBaseScale = new Vector3[n];
                entranceBaseAlpha = new float[n];
                for (int i = 0; i < n; i++) {
                    RectTransform rt = entrances[i].target;
                    if (rt != null) {
                        entranceBasePos[i] = rt.anchoredPosition3D;
                        entranceBaseScale[i] = rt.localScale;
                    }
                    Graphic g = entrances[i].fadeTarget;
                    entranceBaseAlpha[i] = g != null ? g.color.a : 1f;
                }
                entranceCaptured = true;
            }

            if (!parallaxCaptured && enablePointerParallax) {
                if (bgParallaxTarget != null) bgBasePos = bgParallaxTarget.localPosition;
                if (fgTiltTarget != null) fgBaseRot = fgTiltTarget.localRotation;
                parallaxCaptured = true;
            }
        }

        private void PlayEntrances() {
            if (!entranceCaptured || entrances == null) return;
            DOTween.Kill(this);

            for (int i = 0; i < entrances.Length; i++) {
                EntranceEntry e = entrances[i];
                if (e.target == null) continue;

                Vector3 basePos = entranceBasePos[i];
                Vector3 baseScale = entranceBaseScale[i];

                e.target.anchoredPosition3D = basePos + e.offsetFrom;
                e.target.localScale = new Vector3(
                    baseScale.x * e.scaleFrom.x,
                    baseScale.y * e.scaleFrom.y,
                    baseScale.z * e.scaleFrom.z);

                Ease ease = e.useBackEase ? Ease.OutBack : Ease.OutExpo;
                e.target.DOAnchorPos3D(basePos, e.duration).SetDelay(e.delay).SetEase(Ease.OutExpo).SetUpdate(true).SetId(this);
                e.target.DOScale(baseScale, e.duration).SetDelay(e.delay).SetEase(ease, 1.35f).SetUpdate(true).SetId(this);

                if (e.fadeTarget != null) {
                    Color c = e.fadeTarget.color;
                    c.a = 0f;
                    e.fadeTarget.color = c;
                    e.fadeTarget.DOFade(entranceBaseAlpha[i], e.duration * 0.85f).SetDelay(e.delay).SetEase(Ease.OutCubic).SetUpdate(true).SetId(this);
                }
            }
        }

        private void RestoreBases() {
            if (entranceCaptured && entrances != null) {
                for (int i = 0; i < entrances.Length; i++) {
                    RectTransform rt = entrances[i].target;
                    if (rt != null) {
                        rt.anchoredPosition3D = entranceBasePos[i];
                        rt.localScale = entranceBaseScale[i];
                    }
                    Graphic g = entrances[i].fadeTarget;
                    if (g != null) {
                        Color c = g.color;
                        c.a = entranceBaseAlpha[i];
                        g.color = c;
                    }
                }
            }

            if (parallaxCaptured && enablePointerParallax) {
                if (bgParallaxTarget != null) bgParallaxTarget.localPosition = bgBasePos;
                if (fgTiltTarget != null) fgTiltTarget.localRotation = fgBaseRot;
                pointerCurrent = Vector2.zero;
            }
        }

        // 被盖住就停 / Under another screen nothing here can be seen, yet every change would still make the
        // one canvas all screens share batch again. The motion holds and carries on from where it was.
        private bool Covered() {
            if (screen == null) return false;
            UIBase top = UIManager.Inst().Top();
            return top != null && top != screen;
        }

        private void Update() {
            if (Covered()) return;

            float dt = Time.unscaledDeltaTime;
            if (dt > 0.1f) dt = 0.016f;
            elapsed += dt;

            // 1. Continuous Gyroscope Rotators
            if (rotators != null) {
                for (int i = 0; i < rotators.Length; i++) {
                    RectTransform rt = rotators[i].target;
                    if (rt == null) continue;
                    Vector3 e = rt.localEulerAngles;
                    e.z += rotators[i].degreesPerSecond * dt;
                    rt.localEulerAngles = e;
                }
            }

            // 2. 128 BPM Expanding Sonar Pulse Rings
            if (pulseRings != null) {
                for (int i = 0; i < pulseRings.Length; i++) {
                    PulseRingEntry p = pulseRings[i];
                    if (p.target == null || p.period <= 0.01f) continue;
                    float t = Mathf.Repeat((elapsed / p.period) + p.phase, 1f);
                    float eased = 1f - (1f - t) * (1f - t);
                    float sc = Mathf.Lerp(p.minScale, p.maxScale, eased);
                    p.target.localScale = new Vector3(sc, sc, 1f);

                    if (p.graphic != null) {
                        // Crisp fast attack, silky fade-out
                        float a = t < 0.12f ? (t / 0.12f) : (1f - (t - 0.12f) / 0.88f);
                        Color c = p.graphic.color;
                        c.a = a * a * p.maxAlpha;
                        p.graphic.color = c;
                    }
                }
            }

            // 3. Floating Kinetic Shards Along Diagonal Seam
            if (drifters != null) {
                for (int i = 0; i < drifters.Length; i++) {
                    DrifterEntry d = drifters[i];
                    if (d.target == null || d.duration <= 0.01f) continue;
                    float t = Mathf.Repeat((elapsed / d.duration) + d.phase, 1f);
                    float x = d.startPos.x + d.travel.x * t + Mathf.Sin(t * 6.283185f + d.phase * 7f) * 10f;
                    float y = d.startPos.y + d.travel.y * t;
                    d.target.anchoredPosition = new Vector2(x, y);

                    if (d.spinSpeed != 0f) {
                        Vector3 rot = d.target.localEulerAngles;
                        rot.z = (elapsed * d.spinSpeed + d.phase * 360f) % 360f;
                        d.target.localEulerAngles = rot;
                    }

                    if (d.graphic != null) {
                        float envelope = Mathf.Sin(t * Mathf.PI);
                        Color c = d.graphic.color;
                        c.a = envelope * d.maxAlpha;
                        d.graphic.color = c;
                    }
                }
            }

            // 4. Live Rhythmic Equalizer Bars (128 BPM Harmonic Synthesis, Zero GC)
            if (eqBars != null && eqBars.Length > 0) {
                float beatFreq = (eqTempoBpm / 60f) * Mathf.PI;
                float beatPulse = 0.5f + 0.5f * Mathf.Pow(Mathf.Abs(Mathf.Sin(elapsed * beatFreq)), 3f);
                int count = eqBars.Length;
                for (int i = 0; i < count; i++) {
                    RectTransform bar = eqBars[i];
                    if (bar == null) continue;
                    float norm = count > 1 ? (float)i / (count - 1) : 0.5f;
                    float bell = Mathf.Sin(norm * Mathf.PI); // taller in center, tapered at edges
                    float w1 = Mathf.Sin(elapsed * 5.2f + i * 0.65f);
                    float w2 = Mathf.Cos(elapsed * 8.7f - i * 1.15f);
                    float w3 = Mathf.Sin(elapsed * 3.1f + i * 0.35f);
                    float amp = Mathf.Clamp01(0.28f + 0.36f * (0.5f + 0.5f * w1) + 0.22f * (0.5f + 0.5f * w2) + 0.24f * beatPulse * (0.5f + 0.5f * w3));
                    float sy = Mathf.Lerp(eqMinScaleY, eqMaxScaleY, amp * (0.35f + 0.65f * bell));
                    bar.localScale = new Vector3(1f, sy, 1f);
                }
            }

            // 5. Periodic Diagonal Specular Sheen Sweeps
            if (sheenSweeps != null) {
                for (int i = 0; i < sheenSweeps.Length; i++) {
                    SheenEntry s = sheenSweeps[i];
                    if (s.target == null || s.interval <= 0.1f) continue;
                    float cycle = Mathf.Repeat(elapsed + s.phase * s.interval, s.interval);
                    if (cycle <= s.sweepDuration) {
                        float t = cycle / s.sweepDuration;
                        float eased = t * t * (3f - 2f * t);
                        Vector2 p = s.target.anchoredPosition;
                        p.x = Mathf.Lerp(s.startX, s.endX, eased);
                        s.target.anchoredPosition = p;
                        if (s.graphic != null) {
                            Color c = s.graphic.color;
                            c.a = Mathf.Sin(t * Mathf.PI) * s.peakAlpha;
                            s.graphic.color = c;
                        }
                    } else if (s.graphic != null && s.graphic.color.a > 0.001f) {
                        Color c = s.graphic.color;
                        c.a = 0f;
                        s.graphic.color = c;
                    }
                }
            }

            // 6. Subtle Telemetry Alpha Breathers
            if (breathers != null) {
                for (int i = 0; i < breathers.Length; i++) {
                    BreatherEntry b = breathers[i];
                    if (b.graphic == null) continue;
                    float t = 0.5f + 0.5f * Mathf.Sin(elapsed * b.speed + b.phase);
                    Color c = b.graphic.color;
                    c.a = Mathf.Lerp(b.minAlpha, b.maxAlpha, t);
                    b.graphic.color = c;
                }
            }

            // 7. Interactive Mouse-Driven 3D Parallax (LoginUI Only)
            if (enablePointerParallax && parallaxCaptured) {
                Vector2 target = Vector2.zero;
                float sw = Screen.width;
                float sh = Screen.height;
                if (sw > 1f && sh > 1f) {
                    Vector3 mp = Input.mousePosition;
                    if (mp.x >= 0f && mp.x <= sw && mp.y >= 0f && mp.y <= sh) {
                        target.x = Mathf.Clamp((mp.x / sw) * 2f - 1f, -1f, 1f);
                        target.y = Mathf.Clamp((mp.y / sh) * 2f - 1f, -1f, 1f);
                    }
                }
                float lerpT = 1f - Mathf.Exp(-parallaxSmooth * dt);
                pointerCurrent.x = Mathf.Lerp(pointerCurrent.x, target.x, lerpT);
                pointerCurrent.y = Mathf.Lerp(pointerCurrent.y, target.y, lerpT);

                if (bgParallaxTarget != null) {
                    bgParallaxTarget.localPosition = new Vector3(
                        bgBasePos.x + pointerCurrent.x * bgParallaxAmplitude.x,
                        bgBasePos.y + pointerCurrent.y * bgParallaxAmplitude.y,
                        bgBasePos.z);
                }

                if (fgTiltTarget != null) {
                    fgTiltTarget.localRotation = fgBaseRot * Quaternion.Euler(
                        pointerCurrent.y * fgTiltDegrees.x,
                        pointerCurrent.x * fgTiltDegrees.y,
                        0f);
                }
            }
        }
    }
}
