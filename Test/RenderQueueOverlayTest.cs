using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Narazaka.VRChat.CostumeDashboard.Editor.Test
{
    public class RenderQueueOverlayTest
    {
        [Test]
        public void QueueColor_SameStep_SameColor()
        {
            Assert.That(RenderQueueOverlay.QueueColor(2, 5), Is.EqualTo(RenderQueueOverlay.QueueColor(2, 5)));
        }

        [Test]
        public void QueueColor_HigherStep_ShiftsTowardRed()
        {
            var low = RenderQueueOverlay.QueueColor(0, 5);
            var high = RenderQueueOverlay.QueueColor(4, 5);
            Assert.That(low.b, Is.GreaterThan(low.r));
            Assert.That(high.r, Is.GreaterThan(high.b));
        }

        [Test]
        public void QueueColor_SingleStep_UsesLowEnd()
        {
            Assert.That(RenderQueueOverlay.QueueColor(0, 1), Is.EqualTo(RenderQueueOverlay.QueueColor(0, 5)));
        }

        [Test]
        public void QueueColor_UsesOpacity()
        {
            var previous = RenderQueueOverlay.Opacity;
            try
            {
                RenderQueueOverlay.Opacity = 0.4f;
                Assert.That(RenderQueueOverlay.QueueColor(1, 3).a, Is.EqualTo(0.4f).Within(0.001f));
            }
            finally
            {
                RenderQueueOverlay.Opacity = previous;
            }
        }

        [Test]
        public void QueueColor_BrightnessRisesWithStep()
        {
            // 色相だけでは高低の順序が読めないため、明度でも単調に符号化する
            var previous = -1f;
            for (var step = 0; step < 5; step++)
            {
                Color.RGBToHSV(RenderQueueOverlay.QueueColor(step, 5), out _, out var saturation, out var value);
                Assert.That(saturation, Is.EqualTo(1f).Within(0.001f), $"step={step}");
                Assert.That(value, Is.GreaterThan(previous), $"step={step}");
                previous = value;
            }
        }

        [Test]
        public void QueueColor_IgnoresHowFarApartTheQueueValuesAre()
        {
            // 2460,2461,2462 のように詰まっていても、値が離れていても同じ配色になる
            var steps = Enumerable.Range(0, 3).Select(step => RenderQueueOverlay.QueueColor(step, 3)).ToArray();
            Assert.That(steps[0], Is.Not.EqualTo(steps[1]));
            Assert.That(steps[1], Is.Not.EqualTo(steps[2]));

            // 段が等間隔に配色されていること（色相は 1.0 が 0.0 へ折り返すので明度で見る）
            Color.RGBToHSV(steps[0], out _, out _, out var low);
            Color.RGBToHSV(steps[1], out _, out _, out var middle);
            Color.RGBToHSV(steps[2], out _, out _, out var high);
            Assert.That(middle - low, Is.EqualTo(high - middle).Within(0.001f));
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
