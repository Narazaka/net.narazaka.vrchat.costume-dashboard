using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using CRQ = Narazaka.VRChat.ChangeRenderQueue.ChangeRenderQueue;

namespace Narazaka.VRChat.CostumeDashboard.Editor
{
    public static class RenderQueueSetup
    {
        // ChangeRenderQueue 1.1.0 の RenderQueueResolver（ビルド / NDMF プレビュー）と同じ
        // 解決規約に揃えている。ずれると Dashboard の表示と実際の描画順が食い違う
        public static int EffectiveQueue(Renderer renderer, int slotIndex, out CRQ source)
        {
            source = null;
            CRQ wildcard = null;
            foreach (var comp in renderer.GetComponents<CRQ>())
            {
                if (comp.MaterialIndex == slotIndex) source = comp;
                else if (comp.MaterialIndex == -1) wildcard = comp;
            }
            if (source == null) source = wildcard;
            if (source != null) return source.RenderQueue;
            var materials = renderer.sharedMaterials;
            if (slotIndex < 0 || slotIndex >= materials.Length || materials[slotIndex] == null) return -1;
            return materials[slotIndex].renderQueue;
        }

        /// <summary>
        /// レンダラーの指定スロット (materialIndex &gt;= 0) または全スロット (materialIndex == -1,
        /// ワイルドカード) の RenderQueue を設定する。
        /// </summary>
        public static CRQ Set(Renderer renderer, int materialIndex, int queue)
        {
            CRQ target = null;
            foreach (var comp in renderer.GetComponents<CRQ>())
            {
                if (comp.MaterialIndex == materialIndex) target = comp;
            }

            if (target == null)
            {
                target = Undo.AddComponent<CRQ>(renderer.gameObject);
                target.MaterialIndex = materialIndex;
            }
            else
            {
                Undo.RecordObject(target, "Set Render Queue");
            }
            target.RenderQueue = queue;
            EditorUtility.SetDirty(target);
            return target;
        }

        public static CRQ SetAll(Renderer renderer, int queue)
        {
            foreach (var comp in renderer.GetComponents<CRQ>())
            {
                Undo.DestroyObjectImmediate(comp);
            }

            var wildcard = Undo.AddComponent<CRQ>(renderer.gameObject);
            wildcard.MaterialIndex = -1;
            wildcard.RenderQueue = queue;
            EditorUtility.SetDirty(wildcard);
            return wildcard;
        }

        public static void Remove(CRQ component)
        {
            Undo.DestroyObjectImmediate(component);
        }

        /// <summary>レンダラー上の全 ChangeRenderQueue（specific/wildcard 双方）を削除する</summary>
        public static void RemoveAll(Renderer renderer)
        {
            foreach (var comp in renderer.GetComponents<CRQ>())
            {
                Undo.DestroyObjectImmediate(comp);
            }
        }

        public class QueueSummary
        {
            /// <summary>集約対象スロットが1つでもあるか（false のとき Queue/Mixed は無意味）</summary>
            public bool HasValue;
            /// <summary>スロット間で実効値が揃っていないか</summary>
            public bool Mixed;
            /// <summary>HasValue かつ !Mixed のときの共通実効値</summary>
            public int Queue;
            /// <summary>ChangeRenderQueue 由来のスロットが1つでもあるか</summary>
            public bool AnySource;
            /// <summary>スロット別内訳（tooltip 表示用）</summary>
            public List<(int SlotIndex, int Queue, bool FromComponent)> Slots = new List<(int, int, bool)>();
        }

        /// <summary>メッシュ（レンダラー）全体の実効 Render Queue 集約。
        /// マテリアル欠損かつ CRQ も効いていないスロットは実効値 -1 で集約を汚すため除外する</summary>
        public static QueueSummary Summarize(Renderer renderer)
        {
            var summary = new QueueSummary();
            var materials = renderer.sharedMaterials;
            for (var i = 0; i < materials.Length; i++)
            {
                var queue = EffectiveQueue(renderer, i, out var source);
                if (source == null && materials[i] == null) continue;
                summary.Slots.Add((i, queue, source != null));
                if (source != null) summary.AnySource = true;
                if (!summary.HasValue)
                {
                    summary.HasValue = true;
                    summary.Queue = queue;
                }
                else if (summary.Queue != queue)
                {
                    summary.Mixed = true;
                }
            }
            return summary;
        }
    }
}
