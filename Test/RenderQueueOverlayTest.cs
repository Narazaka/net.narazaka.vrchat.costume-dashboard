using NUnit.Framework;
using UnityEngine;

namespace Narazaka.VRChat.CostumeDashboard.Editor.Test
{
    public class RenderQueueOverlayTest
    {
        [Test]
        public void QueueColor_SameQueue_SameColor()
        {
            Assert.That(RenderQueueOverlay.QueueColor(2450, 2000, 2500),
                Is.EqualTo(RenderQueueOverlay.QueueColor(2450, 2000, 2500)));
        }

        [Test]
        public void QueueColor_HigherQueue_ShiftsTowardRed()
        {
            var low = RenderQueueOverlay.QueueColor(2000, 2000, 2500);
            var high = RenderQueueOverlay.QueueColor(2500, 2000, 2500);
            Assert.That(low.b, Is.GreaterThan(low.r));
            Assert.That(high.r, Is.GreaterThan(high.b));
        }

        [Test]
        public void QueueColor_AllSameQueue_UsesLowEnd()
        {
            var uniform = RenderQueueOverlay.QueueColor(2000, 2000, 2000);
            Assert.That(uniform, Is.EqualTo(RenderQueueOverlay.QueueColor(2000, 2000, 2500)));
        }

        [Test]
        public void QueueColor_LeavesOriginalFaintlyVisible()
        {
            var color = RenderQueueOverlay.QueueColor(2250, 2000, 2500);
            Assert.That(color.a, Is.LessThan(1f));
        }

        [Test]
        public void QueueColor_BrightnessRisesWithQueue()
        {
            // 色相だけでは高低の順序が読めないため、明度でも単調に符号化する
            var previous = -1f;
            foreach (var queue in new[] { 2000, 2125, 2250, 2375, 2500 })
            {
                Color.RGBToHSV(RenderQueueOverlay.QueueColor(queue, 2000, 2500), out _, out var saturation, out var value);
                Assert.That(saturation, Is.EqualTo(1f).Within(0.001f), $"queue={queue}");
                Assert.That(value, Is.GreaterThan(previous), $"queue={queue}");
                previous = value;
            }
        }

        [Test]
        public void StripePhase_SpreadsAcrossNeighbours()
        {
            // 隣接する番号どうしの位相が近いと、重なっても縞が埋まらず見分けられない
            for (var i = 0; i < 16; i++)
            {
                var delta = Mathf.Abs(RenderQueueOverlay.StripePhase(i) - RenderQueueOverlay.StripePhase(i + 1));
                Assert.That(Mathf.Min(delta, 1f - delta), Is.GreaterThan(0.2f), $"index={i}");
            }
        }

        [Test]
        public void MeshTag_DoesNotCollideWithNeighbourSolidMark()
        {
            // 単色パスは _MeshTag + 1 を印として書くので、それが他メッシュの識別値と
            // 一致すると重なり判定が壊れる
            var used = new System.Collections.Generic.HashSet<int>();
            for (var i = 0; i < 127; i++)
            {
                var tag = RenderQueueOverlay.MeshTag(i);
                Assert.That(tag, Is.InRange(1, 254), $"index={i}");
                Assert.That(used.Add(tag), Is.True, $"index={i} tag");
                Assert.That(used.Add(tag + 1), Is.True, $"index={i} solid mark");
            }
        }

        [Test]
        public void BuildOverlays_NoRoots_Empty()
        {
            Assert.That(RenderQueueOverlay.BuildOverlays(new GameObject[0]), Is.Empty);
        }
    }
}
