using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Narazaka.VRChat.CostumeDashboard.Editor
{
    public static class RenderQueueOrder
    {
        public class Group
        {
            public readonly List<Renderer> Members = new List<Renderer>();

            /// <summary>グループ内を刻まず全員を同一 Render Queue にする。
            /// 離れた場所にあって重ならないメッシュは前後関係を決める必要がないため、
            /// Render Queue を分けずにまとめられる</summary>
            public bool SameQueue;
        }

        /// <summary>並び順から実効 Render Queue を割り当てる。groups の順・グループ内の順がそのまま
        /// 描画順になる（先頭が最も低い = 奥）。
        /// グループの先頭は start から groupStep 刻みの境界に揃える。ただし同一 Render Queue の
        /// グループは1つの値しか占めず後からその中へ差し込む余地も要らないため、その次のグループ
        /// だけは直後（1刻み）に置く。境界に揃えるので、そこで生じたずれは次のグループで解消する。
        /// 例: 2460,2461 | 2470,2470,2470 | 2471,2472 | 2480,2481,2482</summary>
        public static Dictionary<Renderer, int> Assign(IEnumerable<Group> groups, int start, int groupStep, int innerStep)
        {
            var step = Mathf.Max(1, groupStep);
            var assigned = new Dictionary<Renderer, int>();
            var groupStart = start;
            var previousLast = int.MinValue;
            var previousSameQueue = false;
            foreach (var group in groups)
            {
                var innerStepOfGroup = group.SameQueue ? 0 : innerStep;
                if (previousLast != int.MinValue)
                {
                    groupStart = previousSameQueue
                        ? previousLast + 1
                        : start + ((previousLast - start) / step + 1) * step;
                }
                for (var i = 0; i < group.Members.Count; i++)
                {
                    if (group.Members[i] == null) continue;
                    assigned[group.Members[i]] = groupStart + i * innerStepOfGroup;
                }
                previousLast = groupStart + (group.Members.Count - 1) * innerStepOfGroup;
                previousSameQueue = group.SameQueue;
            }
            return assigned;
        }

        /// <summary>既存の実効 Render Queue からグループ構成を復元する。専用の保存データを持たず、
        /// 他のツールが直接書き換えた Render Queue にも追従できるようにするため。
        /// Assign が次のグループをグループ先頭から groupStep 進めるので、復元も先頭からの差で判定する。
        /// グループ内の幅が groupStep を超えるほど大きなグループは、値だけからは隣接する別グループと
        /// 区別できないため分割される（グループ構成を保存しないことの代償）</summary>
        public static List<Group> RestoreGroups(IEnumerable<(Renderer Renderer, int Queue)> entries, int groupStep)
        {
            var runs = entries
                .Where(entry => entry.Renderer != null)
                .OrderBy(entry => entry.Queue)
                .ThenBy(entry => entry.Renderer.GetInstanceID())
                .GroupBy(entry => entry.Queue)
                .OrderBy(run => run.Key);

            var step = Mathf.Max(1, groupStep);
            var groups = new List<Group>();
            var origin = 0;
            var groupStart = 0;
            foreach (var run in runs)
            {
                if (groups.Count == 0) origin = run.Key;

                // 同じ値が複数あればそれは意図的にまとめられた同一 Render Queue のグループ
                var startsGroup = run.Count() > 1
                    || groups.Count == 0
                    // 同一 Render Queue のグループの次は必ず別グループ（1刻みで置いてある）
                    || groups[groups.Count - 1].SameQueue
                    // Assign が揃える境界に乗っていれば新しいグループ
                    || (run.Key - origin) % step == 0
                    // 他ツールが書いた境界に乗らない値でも、離れていれば別グループとみなす
                    || run.Key - groupStart >= step;

                if (startsGroup)
                {
                    groups.Add(new Group { SameQueue = run.Count() > 1 });
                    groupStart = run.Key;
                }
                groups[groups.Count - 1].Members.AddRange(run.Select(entry => entry.Renderer));
            }
            return groups;
        }
    }
}
