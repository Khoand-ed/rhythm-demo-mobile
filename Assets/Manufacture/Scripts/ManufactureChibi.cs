using System;
using System.Collections.Generic;
using Data.Char;
using DG.Tweening;
using Spine.Unity;
using TMPro;
using Tools;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Promuse.Manufacture {
    /// <summary>
    /// 房间里的一个干员 / One operator on the Manufacture room's floor, the way a gacha game's base shows
    /// them: standing a while, walking somewhere else on the floor, standing again - and stopping to react,
    /// with a line, when tapped.
    ///
    /// 基建骨骼 / Drawn with the operator's base rig - the Building set, which has Move, Relax and
    /// Interact. An operator with no base rig stands in its battle rig instead, breathing in place and
    /// bouncing when tapped, as the room did before it walked.
    ///
    /// 走的是整个格子 / Walking moves this whole slot along the floor, so the tap area and the line's
    /// bubble go with the operator. Where the slot was placed in the prefab is its home: the room picks
    /// slots by it (<see cref="HomeX"/>), and leaving puts the slot back there.
    ///
    /// 预制体里没有美术 / The slot is placed in the prefab - moved by hand there, kept by the tool - and
    /// holds no art. The rig is made here when someone stands in it: the prefab is tracked and the rig can
    /// be local-only art (CharArtOverrides).
    ///
    /// 只有站了人才能点 / The slot's own transparent Image is the tap area, and a raycast target only
    /// while someone stands there, so an empty slot never takes a tap. The rig draws with raycasting off.
    ///
    /// 只是表现 / Presentation only: nothing here reaches the server, and the server replays no part of
    /// Manufacture, so UnityEngine.Random may choose the line, the idle's phase and where to walk.
    /// </summary>
    public class ManufactureChibi : MonoBehaviour, IPointerClickHandler {
        /// <summary>Taps within this long of the last one are ignored.</summary>
        public const float TapCooldown = 1f;

        /// <summary>How long a line stays up.</summary>
        public const float BubbleSeconds = 2.5f;

        /// <summary>Tried in order for an operator whose motion table names no idle - the stage's default.</summary>
        public static readonly string[] IdleNames = { "Idle", "Relax", "Default" };

        /// <summary>A base rig's standing pose, walk and reaction, first name found wins.</summary>
        public static readonly string[] BaseIdleNames = { "Relax", "Default" };
        public static readonly string[] BaseMoveNames = { "Move" };
        public static readonly string[] BaseInteractNames = { "Interact" };

        [Tooltip("Where the operator stands: its bottom middle is the feet. It is what bounces when tapped.")]
        public RectTransform figure;

        [Tooltip("The tap area: this slot's transparent Image, a raycast target only while someone stands here.")]
        public Image hitArea;

        public GameObject bubble;
        public TextMeshProUGUI bubbleText;

        /// <summary>The operator standing here, or null.</summary>
        public string OperatorId { get; private set; }

        public bool IsStanding => graphic != null;

        /// <summary>Walking the floor, rather than standing in place.</summary>
        public bool Walks => wander != null;

        /// <summary>The line on show, or null.</summary>
        public string Saying => bubble != null && bubble.activeSelf ? bubbleText.text : null;

        /// <summary>
        /// 原位 / Where the slot was placed, in floor x - the room orders and picks slots by it. Read off the
        /// slot until someone first stands here; kept from then on, however far they walk.
        /// </summary>
        public float HomeX => homeSet ? homeX : Slot.anchoredPosition.x;

        /// <summary>Raised when this operator speaks, so the room can hush the others.</summary>
        public event Action<ManufactureChibi> Spoke;

        private SkeletonGraphic graphic;
        private ManufactureWander wander;
        private Spine.Animation idle;
        private Spine.Animation move;
        private Spine.Animation interact;
        private IReadOnlyList<string> lines;
        private string lastLine;
        private float nextTap;
        private float bubbleUntil;
        private Tween bounce;
        private float homeX;
        private bool homeSet;
        private Func<Vector2?> floor;
        private float edge;
        private float bubbleX;
        private bool bubbleXSet;

        private RectTransform Slot => (RectTransform)transform;

        // ------------------------------------------------------------------ standing

        /// <summary>
        /// Stands the operator here, <paramref name="height"/> canvas pixels from the feet to the top of the
        /// visible figure (Tools.RigHeight, the stage's measure), times the operator's own heightScale.
        /// With a base rig and a <paramref name="floor"/> to walk, they wander it; otherwise they stand in
        /// place. False, leaving the slot empty, for an operator with neither rig - every one, on a clone
        /// without the local art.
        /// </summary>
        /// <param name="floor">
        /// The floor x the operator may walk between, asked again before every walk (ManufactureWander);
        /// null - always, or at that moment - to stand still.
        /// </param>
        /// <param name="edge">
        /// How far past the floor's ends the room is still clear - the margin the floor keeps from what
        /// stands over it - so a line's bubble near an end is moved in rather than drawn under it.
        /// </param>
        public bool Stand(string id, CharMeta meta, Material material, float height, bool faceLeft, IReadOnlyList<string> said,
                          Func<Vector2?> floor = null, float speed = 0f, float edge = 0f) {
            Leave();
            if (meta == null) return false;

            // 基建骨骼要能站 / A base rig with no standing pose would show its setup pose - every prop its other
            // animations use - or walk on the spot after its first walk: such a rig stands in its battle rig.
            SkeletonDataAsset rig = meta.GetBaseRig();
            Spine.SkeletonData baseData = rig != null ? rig.GetSkeletonData(true) : null;
            bool baseRig = baseData != null && Has(baseData, BaseIdleNames);
            if (!baseRig) rig = meta.GetBattleRig();
            if (rig == null || rig.GetSkeletonData(true) == null) return false;

            if (!homeSet) {
                homeX = Slot.anchoredPosition.x;
                homeSet = true;
            }

            graphic = SkeletonGraphic.NewSkeletonGraphicGameObject(rig, figure, material);
            graphic.name = "Operator (" + id + ")";
            graphic.raycastTarget = false;
            graphic.unscaledTime = true;

            RectTransform rect = graphic.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = Vector2.zero;
            graphic.Initialize(true);

            OperatorMotion motion = meta.GetBattleMotion();
            if (baseRig) {
                idle = Find(BaseIdleNames);
                move = Find(BaseMoveNames);
                interact = Find(BaseInteractNames);
            } else {
                idle = FindIdle(motion);
            }

            // 量的是待机第一帧 / Measured in the idle's first frame, as on the stage, then put back.
            graphic.Skeleton.SetToSetupPose();
            if (idle != null) {
                graphic.AnimationState.SetAnimation(0, idle, false);
                graphic.Update(0f);
            }
            float units = RigHeight.Standing(RigHeight.VisibleTop(graphic.Skeleton), rig, graphic.Skeleton.Data);
            graphic.AnimationState.ClearTracks();
            graphic.Skeleton.SetToSetupPose();

            // SkeletonGraphic draws a rig unit as referencePixelsPerUnit canvas pixels.
            float pixels = units * PixelsPerUnit();
            float scale = RigHeight.ScaleFor(pixels, height, motion != null ? motion.heightScale : 1f);
            rect.localScale = new Vector3(scale, scale, 1f);

            // 会走才走 / A rig that can walk, on a floor wide enough, wanders it from home.
            this.floor = floor;
            this.edge = edge;
            if (move != null && floor != null && speed > 0f) {
                wander = new ManufactureWander(homeX, floor, speed, faceLeft, () => UnityEngine.Random.value);
            }

            Face(faceLeft);

            // 各自的节奏 / Each breathes out of step with the others.
            if (idle != null) {
                Spine.TrackEntry entry = graphic.AnimationState.SetAnimation(0, idle, true);
                entry.TrackTime = UnityEngine.Random.value * idle.Duration;

                // 道具先藏好 / Posed now, not on the rig's next update: a base rig's setup pose shows every
                // prop its other animations use - a lamp, a training dummy, a sword - and a slot filled
                // after this frame's update would draw them for a frame.
                graphic.Update(0f);
            }

            OperatorId = id;
            lines = said;
            lastLine = null;
            hitArea.raycastTarget = true;
            return true;
        }

        /// <summary>Empties the slot, and puts it back where it was placed.</summary>
        public void Leave() {
            bounce?.Kill();
            bounce = null;
            if (figure != null) figure.localScale = Vector3.one;

            if (graphic != null) {
                if (Application.isPlaying) Destroy(graphic.gameObject);
                else DestroyImmediate(graphic.gameObject);
            }

            if (homeSet) Slot.anchoredPosition = new Vector2(homeX, Slot.anchoredPosition.y);

            graphic = null;
            wander = null;
            floor = null;
            idle = move = interact = null;
            OperatorId = null;
            lines = null;
            lastLine = null;
            nextTap = 0f;
            Hush();
            if (hitArea != null) hitArea.raycastTarget = false;
        }

        // ------------------------------------------------------------------ tapping

        public void OnPointerClick(PointerEventData eventData) => Tap();

        /// <summary>
        /// 点一下 / A tap: the operator stops to react - the rig's Interact, or a bounce for a rig without
        /// one - and says a line, never the one just said. A tap within a second of the last is ignored,
        /// so holding a finger on the operator does not stack reactions or flicker lines.
        /// </summary>
        public void Tap() {
            if (graphic == null || Time.unscaledTime < nextTap) return;
            nextTap = Time.unscaledTime + TapCooldown;

            // 站住说话 / They stop for as long as the line is up, whichever reaction plays, so the bubble never
            // slides away with them mid-line.
            if (interact != null) {
                wander?.Interact(Mathf.Max(interact.Duration, BubbleSeconds));
                graphic.AnimationState.SetAnimation(0, interact, false);
                if (idle != null) graphic.AnimationState.AddAnimation(0, idle, true, 0f);
            } else {
                if (wander != null) {
                    wander.Interact(BubbleSeconds);
                    Play(ManufactureWander.Pose.Relax);
                }
                bounce?.Kill();
                figure.localScale = Vector3.one;
                bounce = figure.DOPunchScale(new Vector3(0.06f, 0.12f, 0f), 0.2f, 6, 0.5f).SetUpdate(true);
            }

            string line = ManufactureLines.Pick(lines, lastLine, n => UnityEngine.Random.Range(0, n));
            if (string.IsNullOrEmpty(line)) return;

            lastLine = line;
            bubbleText.text = line;
            KeepBubbleInside();
            bubble.SetActive(true);
            bubbleUntil = Time.unscaledTime + BubbleSeconds;
            Spoke?.Invoke(this);
        }

        /// <summary>Takes the line down.</summary>
        public void Hush() {
            if (bubble != null) bubble.SetActive(false);
            bubbleUntil = 0f;
        }

        private void Update() {
            if (bubbleUntil > 0f && Time.unscaledTime >= bubbleUntil) Hush();
            if (wander == null || graphic == null) return;

            if (wander.Step(Time.unscaledDeltaTime)) Play(wander.Current);

            Slot.anchoredPosition = new Vector2(wander.X, Slot.anchoredPosition.y);
            Face(wander.FaceLeft);
        }

        private void OnDisable() {
            bounce?.Kill(true);
            bounce = null;
        }

        // ------------------------------------------------------------------ helpers

        // 换动作 / Each pose's animation. Interact was started by the tap itself, with the stand queued
        // after it, so the end of a reaction only has to be left alone.
        private void Play(ManufactureWander.Pose pose) {
            switch (pose) {
                case ManufactureWander.Pose.Move:
                    if (move != null) graphic.AnimationState.SetAnimation(0, move, true);
                    break;
                case ManufactureWander.Pose.Relax:
                    Spine.TrackEntry current = graphic.AnimationState.GetCurrent(0);
                    if (idle != null && (current == null || current.Animation != idle)) graphic.AnimationState.SetAnimation(0, idle, true);
                    break;
            }
        }

        // 气泡不进卡片底下 / The bubble is wider than the operator: near an end of the floor it moves in, so
        // it stays inside the clear room - the floor plus the edge it keeps - and none of it is drawn under a
        // station card.
        private void KeepBubbleInside() {
            RectTransform box = bubble.transform as RectTransform;
            if (box == null) return;

            if (!bubbleXSet) {
                bubbleX = box.anchoredPosition.x;
                bubbleXSet = true;
            }

            float shift = 0f;
            Vector2? clear = floor?.Invoke();
            if (clear.HasValue) {
                float half = box.rect.width * 0.5f;
                float x = Slot.anchoredPosition.x + bubbleX;
                shift = ShiftInside(x - half, x + half, clear.Value.x - edge, clear.Value.y + edge);
            }

            box.anchoredPosition = new Vector2(bubbleX + shift, box.anchoredPosition.y);
        }

        /// <summary>
        /// How far to move something spanning <paramref name="left"/> to <paramref name="right"/> so it lies
        /// inside <paramref name="lo"/> to <paramref name="hi"/>: 0 when it already does. Something wider
        /// than the space is lined up on its left.
        /// </summary>
        public static float ShiftInside(float left, float right, float lo, float hi) {
            if (left < lo) return lo - left;
            if (right > hi) return Mathf.Max(hi - right, lo - left);
            return 0f;
        }

        private static bool Has(Spine.SkeletonData data, string[] names) {
            foreach (string animationName in names) {
                if (!string.IsNullOrEmpty(animationName) && data.FindAnimation(animationName) != null) return true;
            }
            return false;
        }

        // 朝向 / Rigs are drawn facing right.
        private void Face(bool left) {
            graphic.Skeleton.ScaleX = left ? -1f : 1f;
        }

        private Spine.Animation Find(string[] names) {
            Spine.SkeletonData data = graphic.Skeleton.Data;
            foreach (string animationName in names) {
                Spine.Animation found = string.IsNullOrEmpty(animationName) ? null : data.FindAnimation(animationName);
                if (found != null) return found;
            }
            return null;
        }

        private Spine.Animation FindIdle(OperatorMotion motion) {
            if (motion != null && motion.idle != null && motion.idle.IsSet) {
                Spine.Animation own = Find(motion.idle.names);
                if (own != null) return own;
            }

            return Find(IdleNames);
        }

        private float PixelsPerUnit() {
            Canvas canvas = graphic.canvas;
            return canvas == null ? 100f : canvas.referencePixelsPerUnit;
        }
    }
}
