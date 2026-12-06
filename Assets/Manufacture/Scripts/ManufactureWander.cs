using System;
using UnityEngine;

namespace Promuse.Manufacture {
    /// <summary>
    /// 在房间里走来走去 / How one operator wanders the Manufacture room's floor, the way a gacha game's base
    /// chibis do: stand a while, walk to somewhere else on the floor, stand again. A tap stops them where
    /// they are to react, then they stand and carry on.
    ///
    /// 只有逻辑 / Only the decisions, in floor x and seconds: where they are, which way they face and which
    /// pose they are in. ManufactureChibi plays the poses on the rig and moves the slot. Plain C# so the
    /// rules are tested without a rig or a frame.
    ///
    /// 只是表现 / Presentation: the server replays no part of Manufacture, so the chance is the caller's -
    /// UnityEngine.Random in the room, a fixed sequence in a test.
    /// </summary>
    public sealed class ManufactureWander {
        public enum Pose { Relax, Move, Interact }

        /// <summary>The shortest walk worth taking, in canvas pixels: a step shorter than this looks like a twitch.</summary>
        public const float MinStep = 80f;

        /// <summary>How long they stand between walks, in seconds: somewhere in this range, chosen each time.</summary>
        public const float RelaxMin = 2f;
        public const float RelaxMax = 6f;

        public float MinX { get; }
        public float MaxX { get; }

        /// <summary>Canvas pixels a second.</summary>
        public float Speed { get; }

        public Pose Current { get; private set; }
        public float X { get; private set; }
        public bool FaceLeft { get; private set; }

        /// <summary>Where the walk in progress ends; meaningless outside <see cref="Pose.Move"/>.</summary>
        public float Target { get; private set; }

        private readonly Func<float> random;
        private float timer;

        /// <param name="random">0 to 1, inclusive of 0.</param>
        public ManufactureWander(float x, float minX, float maxX, float speed, bool faceLeft, Func<float> random) {
            MinX = Mathf.Min(minX, maxX);
            MaxX = Mathf.Max(minX, maxX);
            Speed = Mathf.Max(0f, speed);
            this.random = random ?? (() => 0.5f);

            X = Mathf.Clamp(x, MinX, MaxX);
            FaceLeft = faceLeft;
            Rest();
        }

        /// <summary>The floor is wide enough to walk on at all.</summary>
        public bool CanWalk => Speed > 0f && MaxX - MinX >= MinStep;

        /// <summary>
        /// Advances <paramref name="seconds"/>. True when the pose changed, so the caller starts its
        /// animation; X and FaceLeft are read every frame regardless.
        /// </summary>
        public bool Step(float seconds) {
            if (seconds <= 0f) return false;

            switch (Current) {
                case Pose.Relax:
                    timer -= seconds;
                    return timer <= 0f && Walk();

                case Pose.Move: {
                    float left = Target - X;
                    float step = Speed * seconds;
                    if (Mathf.Abs(left) <= step) {
                        X = Target;
                        Rest();
                        return true;
                    }

                    X += Mathf.Sign(left) * step;
                    return false;
                }

                case Pose.Interact:
                    timer -= seconds;
                    if (timer > 0f) return false;
                    Rest();
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 被点了 / Tapped: stop where they stand, facing as they were, and react for
        /// <paramref name="seconds"/> - the Interact animation's length - then stand and carry on.
        /// </summary>
        public void Interact(float seconds) {
            Current = Pose.Interact;
            timer = Mathf.Max(0f, seconds);
        }

        private void Rest() {
            Current = Pose.Relax;
            timer = Mathf.Lerp(RelaxMin, RelaxMax, random());
        }

        // 去别处 / Somewhere at least MinStep away: a pick too close goes MinStep on, the other way when
        // that would leave the floor. A floor too narrow to walk on keeps them standing.
        private bool Walk() {
            if (!CanWalk) {
                Rest();
                return false;
            }

            float to = Mathf.Lerp(MinX, MaxX, random());
            if (Mathf.Abs(to - X) < MinStep) {
                float side = to >= X ? 1f : -1f;
                to = X + side * MinStep;
                if (to > MaxX || to < MinX) to = X - side * MinStep;
                to = Mathf.Clamp(to, MinX, MaxX);
            }

            Target = to;
            FaceLeft = to < X;
            Current = Pose.Move;
            return true;
        }
    }
}
