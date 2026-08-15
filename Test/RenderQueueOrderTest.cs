using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Narazaka.VRChat.CostumeDashboard.Editor.Test
{
    public class RenderQueueOrderTest : UndoCleanupTestBase
    {
        readonly List<Renderer> renderers = new List<Renderer>();

        Renderer Make(string name)
        {
            var go = Track(new GameObject(name));
            var renderer = go.AddComponent<SkinnedMeshRenderer>();
            renderers.Add(renderer);
            return renderer;
        }

        [TearDown]
        public void ClearRenderers() => renderers.Clear();

        [Test]
        public void Assign_NumbersWithinGroupThenJumpsByGroupStep()
        {
            var a = Make("a");
            var b = Make("b");
            var c = Make("c");

            var assigned = RenderQueueOrder.Assign(
                new[] { new[] { a, b }, new[] { c } }, start: 2000, groupStep: 10, innerStep: 1);

            Assert.That(assigned[a], Is.EqualTo(2000));
            Assert.That(assigned[b], Is.EqualTo(2001));
            Assert.That(assigned[c], Is.EqualTo(2010));
        }

        [Test]
        public void Assign_InnerStepZero_SharesOneQueueWithinGroup()
        {
            var a = Make("a");
            var b = Make("b");
            var c = Make("c");

            var assigned = RenderQueueOrder.Assign(
                new[] { new[] { a, b }, new[] { c } }, start: 2000, groupStep: 10, innerStep: 0);

            Assert.That(assigned[a], Is.EqualTo(2000));
            Assert.That(assigned[b], Is.EqualTo(2000));
            Assert.That(assigned[c], Is.EqualTo(2010));
        }

        [Test]
        public void Assign_GroupWiderThanGroupStep_DoesNotCollide()
        {
            // グループ内の幅が groupStep を超えても、次のグループと値が重ならない
            var wide = Enumerable.Range(0, 15).Select(i => Make($"wide{i}")).ToArray();
            var next = Make("next");

            var assigned = RenderQueueOrder.Assign(
                new[] { wide, new[] { next } }, start: 2000, groupStep: 10, innerStep: 1);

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
            Assert.That(groups[0], Is.EqualTo(new[] { a, b }));
            Assert.That(groups[1], Is.EqualTo(new[] { c }));
        }

        [Test]
        public void RestoreGroups_GapBelowGroupStep_StaysInSameGroup()
        {
            var a = Make("a");
            var b = Make("b");

            var groups = RenderQueueOrder.RestoreGroups(new[] { (a, 2000), (b, 2009) }, groupStep: 10);

            Assert.That(groups.Count, Is.EqualTo(1));
            Assert.That(groups[0].Count, Is.EqualTo(2));
        }

        [Test]
        public void RestoreGroups_SortsByQueueRegardlessOfInputOrder()
        {
            var high = Make("high");
            var low = Make("low");

            var groups = RenderQueueOrder.RestoreGroups(new[] { (high, 2005), (low, 2000) }, groupStep: 10);

            Assert.That(groups[0], Is.EqualTo(new[] { low, high }));
        }

        [Test]
        public void RestoreGroups_ThenAssign_ReproducesOriginalQueues()
        {
            var a = Make("a");
            var b = Make("b");
            var c = Make("c");
            var original = new[] { (a, 2000), (b, 2001), (c, 2010) };

            var groups = RenderQueueOrder.RestoreGroups(original, groupStep: 10);
            var assigned = RenderQueueOrder.Assign(groups, start: 2000, groupStep: 10, innerStep: 1);

            foreach (var (renderer, queue) in original)
            {
                Assert.That(assigned[renderer], Is.EqualTo(queue), renderer.name);
            }
        }
    }
}
