using System;
using System.Collections.Generic;
using NUnit.Framework;
using Promuse.Manufacture;

// 在房间里走来走去 / How an operator wanders the Manufacture room's floor: stand a while, walk somewhere at
// least a step away, stand again; a tap stops them to react, then they stand and carry on. The chance is a
// fixed sequence here, so every decision is the one written down.
public class ManufactureWanderTests
{
    private const float Tolerance = 0.001f;

    // 0 to 1, in turn, then the last one again.
    private static Func<float> Sequence(params float[] values)
    {
        var queue = new Queue<float>(values);
        float last = values.Length > 0 ? values[values.Length - 1] : 0.5f;
        return () => queue.Count > 0 ? (last = queue.Dequeue()) : last;
    }

    [Test]
    public void TheyStandFirst_ForAsLongAsTheChanceSays()
    {
        // 0.5 between RelaxMin and RelaxMax.
        var wander = new ManufactureWander(0f, -400f, 400f, 70f, false, Sequence(0.5f, 0.9f));
        float rest = (ManufactureWander.RelaxMin + ManufactureWander.RelaxMax) * 0.5f;

        Assert.AreEqual(ManufactureWander.Pose.Relax, wander.Current);
        Assert.IsFalse(wander.Step(rest - 0.01f), "still standing");
        Assert.IsTrue(wander.Step(0.02f), "then off they go");
        Assert.AreEqual(ManufactureWander.Pose.Move, wander.Current);
    }

    [Test]
    public void TheyWalkAtTheirSpeed_FacingTheWayTheyGo_AndStandWhereTheyArrive()
    {
        // Stand for RelaxMin, then walk to 0.9 of the floor: -400 + 0.9 * 800 = 320.
        var wander = new ManufactureWander(0f, -400f, 400f, 100f, true, Sequence(0f, 0.9f, 0.5f));
        wander.Step(ManufactureWander.RelaxMin);

        Assert.AreEqual(320f, wander.Target, Tolerance);
        Assert.IsFalse(wander.FaceLeft, "going right");

        Assert.IsFalse(wander.Step(1f));
        Assert.AreEqual(100f, wander.X, Tolerance, "a second at 100 pixels a second");

        Assert.IsTrue(wander.Step(3f), "arrived: the pose changes");
        Assert.AreEqual(320f, wander.X, Tolerance, "never past the target");
        Assert.AreEqual(ManufactureWander.Pose.Relax, wander.Current);
    }

    [Test]
    public void APickTooClose_GoesAStepOn_OrBackWhenThatLeavesTheFloor()
    {
        // At 0, a pick of 0.5 is 0 - no walk at all - so it goes MinStep on.
        var near = new ManufactureWander(0f, -400f, 400f, 70f, false, Sequence(0f, 0.5f));
        near.Step(ManufactureWander.RelaxMin);
        Assert.AreEqual(ManufactureWander.MinStep, near.Target, Tolerance);

        // At the right wall, a step on would leave the floor: it goes back instead.
        var atWall = new ManufactureWander(400f, -400f, 400f, 70f, false, Sequence(0f, 0.99f));
        atWall.Step(ManufactureWander.RelaxMin);
        Assert.AreEqual(400f - ManufactureWander.MinStep, atWall.Target, Tolerance);
        Assert.IsTrue(atWall.FaceLeft);
    }

    [Test]
    public void ANarrowFloor_KeepsThemStanding()
    {
        var wander = new ManufactureWander(0f, -20f, 20f, 70f, false, Sequence(0f));

        Assert.IsFalse(wander.CanWalk);
        Assert.IsFalse(wander.Step(ManufactureWander.RelaxMax + 1f));
        Assert.AreEqual(ManufactureWander.Pose.Relax, wander.Current);
        Assert.AreEqual(0f, wander.X, Tolerance);
    }

    [Test]
    public void ATap_StopsThemWhereTheyAre_ThenTheyStandAndCarryOn()
    {
        var wander = new ManufactureWander(0f, -400f, 400f, 100f, false, Sequence(0f, 0.9f, 0f, 0f));
        wander.Step(ManufactureWander.RelaxMin);
        wander.Step(1f);
        float stoppedAt = wander.X;

        wander.Interact(1.5f);
        Assert.AreEqual(ManufactureWander.Pose.Interact, wander.Current);
        Assert.IsFalse(wander.Step(1f), "reacting");
        Assert.AreEqual(stoppedAt, wander.X, Tolerance, "no walking while reacting");

        Assert.IsTrue(wander.Step(1f), "the reaction is over");
        Assert.AreEqual(ManufactureWander.Pose.Relax, wander.Current);
        Assert.IsTrue(wander.Step(ManufactureWander.RelaxMin), "and they walk again");
    }

    // ------------------------------------------------------------------ the floor between the cards

    [Test]
    public void TheFloor_IsTheStretchBetweenTheCards_ThatHomeIsIn()
    {
        // A 2400-wide room, a card over each side as on a 20:9 phone, 90 kept from walls and cards.
        var cards = new[] { new UnityEngine.Vector2(-1136f, -656f), new UnityEngine.Vector2(656f, 1136f) };

        UnityEngine.Vector2? span = ManufactureRoom.Span(0f, -1200f, 1200f, cards, 90f);

        Assert.IsTrue(span.HasValue);
        Assert.AreEqual(-566f, span.Value.x, Tolerance);
        Assert.AreEqual(566f, span.Value.y, Tolerance);
    }

    [Test]
    public void WithNothingOverTheFloor_OnlyTheWallsBound()
    {
        UnityEngine.Vector2? span = ManufactureRoom.Span(150f, -1200f, 1200f, new UnityEngine.Vector2[0], 90f);

        Assert.AreEqual(-1110f, span.Value.x, Tolerance);
        Assert.AreEqual(1110f, span.Value.y, Tolerance);
    }

    [Test]
    public void AHomeUnderACard_StandsStill()
    {
        var cards = new[] { new UnityEngine.Vector2(-400f, 400f) };

        Assert.IsFalse(ManufactureRoom.Span(0f, -1200f, 1200f, cards, 90f).HasValue, "under the card");
        Assert.IsFalse(ManufactureRoom.Span(450f, -1200f, 1200f, cards, 90f).HasValue, "inside the margin");
        Assert.AreEqual(490f, ManufactureRoom.Span(600f, -1200f, 1200f, cards, 90f).Value.x, Tolerance, "clear of it");
    }

    // ------------------------------------------------------------------ the floor, asked before every walk

    [Test]
    public void NoFloorYet_TheyStand_ThenWalkOnceThereIsOne()
    {
        // The station cards are switched on after the room is drawn: until the floor is measured, no walk.
        UnityEngine.Vector2? now = null;
        var wander = new ManufactureWander(0f, () => now, 70f, false, Sequence(0f, 0.9f));

        Assert.IsFalse(wander.Step(ManufactureWander.RelaxMin), "nothing to walk on");
        Assert.AreEqual(ManufactureWander.Pose.Relax, wander.Current);

        now = new UnityEngine.Vector2(-400f, 400f);
        Assert.IsTrue(wander.Step(ManufactureWander.RelaxMax), "the floor is there now");
        Assert.AreEqual(ManufactureWander.Pose.Move, wander.Current);
    }

    [Test]
    public void AFloorThatShrinks_IsWhereTheNextWalkGoes()
    {
        // The window narrows (split screen): the cards move in, and the next walk stays between them.
        UnityEngine.Vector2? now = new UnityEngine.Vector2(-560f, 560f);
        var wander = new ManufactureWander(0f, () => now, 70f, false, Sequence(0f, 0.99f));

        now = new UnityEngine.Vector2(-320f, 320f);
        wander.Step(ManufactureWander.RelaxMin);

        Assert.AreEqual(-320f, wander.MinX, Tolerance);
        Assert.AreEqual(320f, wander.MaxX, Tolerance);
        Assert.LessOrEqual(wander.Target, 320f);
    }

    [Test]
    public void ABubbleNearAnEnd_MovesIn_AndOnlyAsFarAsItMust()
    {
        // A 360 px bubble over feet at 566, the clear room ending at 656 (the card's edge): 90 px in.
        Assert.AreEqual(-90f, ManufactureChibi.ShiftInside(386f, 746f, -656f, 656f), Tolerance);
        Assert.AreEqual(90f, ManufactureChibi.ShiftInside(-746f, -386f, -656f, 656f), Tolerance);
        Assert.AreEqual(0f, ManufactureChibi.ShiftInside(-180f, 180f, -656f, 656f), Tolerance, "already inside");
        Assert.AreEqual(10f, ManufactureChibi.ShiftInside(-110f, 250f, -100f, 100f), Tolerance, "wider than the room: lined up on its left");
    }

    [Test]
    public void TheyStartInsideTheFloor_WhereverTheSlotWas()
    {
        var wander = new ManufactureWander(900f, -400f, 400f, 70f, false, Sequence(0.5f));

        Assert.AreEqual(400f, wander.X, Tolerance);
    }
}
