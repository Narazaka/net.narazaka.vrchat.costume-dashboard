using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Narazaka.VRChat.CostumeDashboard.Editor.Test
{
    public class RenderQueueOrderTest : UndoCleanupTestBase
    {
        Renderer Make(string name) => Track(new GameObject(name)).AddComponent<SkinnedMeshRenderer>();

        static RenderQueueOrder.Group Group(bool sameQueue, params Renderer[] members)
        {
            var group = new RenderQueueOrder.Group { SameQueue = sameQueue };
            group.Members.AddRange(members);
            return group;
        }

        [Test]
        public void Assign_NumbersWithinGroupThenJumpsByGroupStep()
        {
            var a = Make("a");
            var b = Make("b");
            var c = Make("c");

            var assigned = RenderQueueOrder.Assign(
                new[] { Group(false, a, b), Group(false, c) }, start: 2000, groupStep: 10, innerStep: 1);

            Assert.That(assigned[a], Is.EqualTo(2000));
            Assert.That(assigned[b], Is.EqualTo(2001));
            Assert.That(assigned[c], Is.EqualTo(2010));
        }

        [Test]
        public void Assign_SameQueueGroup_SharesOneQueue()
        {
            var a = Make("a");
            var b = Make("b");
            var c = Make("c");

            var assigned = RenderQueueOrder.Assign(
                new[] { Group(true, a, b), Group(false, c) }, start: 2000, groupStep: 10, innerStep: 1);

            Assert.That(assigned[a], Is.EqualTo(2000));
            Assert.That(assigned[b], Is.EqualTo(2000));
            // 同一 RQ グループは1つの値しか占めないので、次のグループは直後に置く
            Assert.That(assigned[c], Is.EqualTo(2001));
        }

        [Test]
        public void Assign_SameQueueShiftsOnlyTheNextGroup()
        {
            var a = Make("a");
            var b = Make("b");
            var x = Make("x");
            var y = Make("y");
            var z = Make("z");
            var c = Make("c");
            var d = Make("d");
            var e = Make("e");
            var f = Make("f");
            var g = Make("g");

            var assigned = RenderQueueOrder.Assign(
                new[] { Group(false, a, b), Group(true, x, y, z), Group(false, c, d), Group(false, e, f, g) },
                start: 2460, groupStep: 10, innerStep: 1);

            Assert.That(new[] { assigned[a], assigned[b] }, Is.EqualTo(new[] { 2460, 2461 }));
            Assert.That(new[] { assigned[x], assigned[y], assigned[z] }, Is.EqualTo(new[] { 2470, 2470, 2470 }));
            // 同一 RQ の直後だけ1刻み
            Assert.That(new[] { assigned[c], assigned[d] }, Is.EqualTo(new[] { 2471, 2472 }));
            // その次は境界に戻る（ずれを持ち越さない）
            Assert.That(new[] { assigned[e], assigned[f], assigned[g] }, Is.EqualTo(new[] { 2480, 2481, 2482 }));
        }

        [Test]
        public void RestoreGroups_ThenAssign_ReproducesTheSameQueueExample()
        {
            var renderers = Enumerable.Range(0, 10).Select(i => Make($"m{i}")).ToArray();
            var queues = new[] { 2460, 2461, 2470, 2470, 2470, 2471, 2472, 2480, 2481, 2482 };
            var original = renderers.Zip(queues, (renderer, queue) => (renderer, queue)).ToArray();

            var groups = RenderQueueOrder.RestoreGroups(original, groupStep: 10);
            Assert.That(groups.Select(group => group.Members.Count), Is.EqualTo(new[] { 2, 3, 2, 3 }));
            Assert.That(groups.Select(group => group.SameQueue), Is.EqualTo(new[] { false, true, false, false }));

            var assigned = RenderQueueOrder.Assign(groups, start: 2460, groupStep: 10, innerStep: 1);
            foreach (var (renderer, queue) in original)
            {
                Assert.That(assigned[renderer], Is.EqualTo(queue), renderer.name);
            }
        }

        [Test]
        public void Assign_SameQueueIsPerGroup_NotGlobal()
        {
            var a = Make("a");
            var b = Make("b");
            var c = Make("c");
            var d = Make("d");

            var assigned = RenderQueueOrder.Assign(
                new[] { Group(true, a, b), Group(false, c, d) }, start: 2000, groupStep: 10, innerStep: 1);

            Assert.That(assigned[a], Is.EqualTo(assigned[b]));
            Assert.That(assigned[d], Is.EqualTo(assigned[c] + 1));
        }

        [Test]
        public void Assign_InnerStepZero_SharesOneQueueEvenWithoutFlag()
        {
            var a = Make("a");
            var b = Make("b");

            var assigned = RenderQueueOrder.Assign(
                new[] { Group(false, a, b) }, start: 2000, groupStep: 10, innerStep: 0);

            Assert.That(assigned[a], Is.EqualTo(assigned[b]));
        }

        [Test]
        public void Assign_GroupWiderThanGroupStep_DoesNotCollide()
        {
            // グループ内の幅が groupStep を超えても、次のグループと値が重ならない
            var wide = Enumerable.Range(0, 15).Select(i => Make($"wide{i}")).ToArray();
            var next = Make("next");

            var assigned = RenderQueueOrder.Assign(
                new[] { Group(false, wide), Group(false, next) }, start: 2000, groupStep: 10, innerStep: 1);

            Assert.That(assigned[wide[14]], Is.EqualTo(2014));
            Assert.That(assigned[next], Is.GreaterThan(assigned[wide[14]]));
        }

        [Test]
        public void RestoreGroups_SplitsWhereGapReachesGroupStep()
        {
            var a = Make("a");
            var b = Make("b");
            var c = Make("c");

            var groups = RenderQueueOrder.RestoreGroups(
                new[] { (a, 2000), (b, 2001), (c, 2011) }, groupStep: 10);

            Assert.That(groups.Count, Is.EqualTo(2));
            Assert.That(groups[0].Members, Is.EqualTo(new[] { a, b }));
            Assert.That(groups[1].Members, Is.EqualTo(new[] { c }));
        }

        [Test]
        public void RestoreGroups_GapBelowGroupStep_StaysInSameGroup()
        {
            var a = Make("a");
            var b = Make("b");

            var groups = RenderQueueOrder.RestoreGroups(new[] { (a, 2000), (b, 2009) }, groupStep: 10);

            Assert.That(groups.Count, Is.EqualTo(1));
            Assert.That(groups[0].Members.Count, Is.EqualTo(2));
        }

        [Test]
        public void RestoreGroups_AllMembersShareQueue_MarksSameQueue()
        {
            var a = Make("a");
            var b = Make("b");
            var c = Make("c");

            var groups = RenderQueueOrder.RestoreGroups(
                new[] { (a, 2000), (b, 2000), (c, 2010) }, groupStep: 10);

            Assert.That(groups[0].SameQueue, Is.True);
            // 1つしかないグループは「まとめてある」とは言えないので立てない
            Assert.That(groups[1].SameQueue, Is.False);
        }

        [Test]
        public void RestoreGroups_MembersDiffer_DoesNotMarkSameQueue()
        {
            var a = Make("a");
            var b = Make("b");

            var groups = RenderQueueOrder.RestoreGroups(new[] { (a, 2000), (b, 2001) }, groupStep: 10);

            Assert.That(groups[0].SameQueue, Is.False);
        }

        [Test]
        public void RestoreGroups_SortsByQueueRegardlessOfInputOrder()
        {
            var high = Make("high");
            var low = Make("low");

            var groups = RenderQueueOrder.RestoreGroups(new[] { (high, 2005), (low, 2000) }, groupStep: 10);

            Assert.That(groups[0].Members, Is.EqualTo(new[] { low, high }));
        }

        [Test]
        public void RestoreGroups_ThenAssign_ReproducesOriginalQueues()
        {
            var a = Make("a");
            var b = Make("b");
            var x = Make("x");
            var y = Make("y");
            var z = Make("z");
            var c = Make("c");
            var d = Make("d");
            // 真ん中のグループは同一 RQ にまとめてある
            var original = new[] { (a, 2460), (b, 2461), (x, 2470), (y, 2470), (z, 2470), (c, 2471), (d, 2472) };

            var groups = RenderQueueOrder.RestoreGroups(original, groupStep: 10);
            var assigned = RenderQueueOrder.Assign(groups, start: 2460, groupStep: 10, innerStep: 1);

            foreach (var (renderer, queue) in original)
            {
                Assert.That(assigned[renderer], Is.EqualTo(queue), renderer.name);
            }
        }
    }
}
