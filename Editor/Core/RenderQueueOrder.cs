using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Narazaka.VRChat.CostumeDashboard.Editor
{
    public static class RenderQueueOrder
    {
        /// <summary>並び順から実効 Render Queue を割り当てる。groups の順・グループ内の順がそのまま
        /// 描画順になる（先頭が最も低い = 奥）。innerStep 0 でグループ内が同一 Render Queue になる。
        /// 次のグループの開始位置は groupStep 進めるが、グループ内の幅がそれを超える場合は
        /// 値が衝突しないよう幅の分だけ進める</summary>
        public static Dictionary<Renderer, int> Assign(IEnumerable<IReadOnlyList<Renderer>> groups, int start, int groupStep, int innerStep)
        {
            var assigned = new Dictionary<Renderer, int>();
            var groupStart = start;
            foreach (var group in groups)
            {
                for (var i = 0; i < group.Count; i++)
                {
                    if (group[i] == null) continue;
                    assigned[group[i]] = groupStart + i * innerStep;
                }
                groupStart += Mathf.Max(groupStep, (group.Count - 1) * innerStep + 1);
            }
            return assigned;
        }

        /// <summary>既存の実効 Render Queue からグループ構成を復元する。専用の保存データを持たず、
        /// 他のツールが直接書き換えた Render Queue にも追従できるようにするため。
        /// Assign が次のグループをグループ先頭から groupStep 進めるので、復元も先頭からの差で判定する。
        /// グループ内の幅が groupStep を超えるほど大きなグループは、値だけからは隣接する別グループと
        /// 区別できないため分割される（グループ構成を保存しないことの代償）</summary>
        public static List<List<Renderer>> RestoreGroups(IEnumerable<(Renderer Renderer, int Queue)> entries, int groupStep)
        {
            var groups = new List<List<Renderer>>();
            var ordered = entries
                .Where(entry => entry.Renderer != null)
                .OrderBy(entry => entry.Queue)
                .ThenBy(entry => entry.Renderer.GetInstanceID())
                .ToList();

            var groupStart = 0;
            foreach (var entry in ordered)
            {
                if (groups.Count == 0 || entry.Queue - groupStart >= groupStep)
                {
                    groups.Add(new List<Renderer>());
                    groupStart = entry.Queue;
                }
                groups[groups.Count - 1].Add(entry.Renderer);
            }
            return groups;
        }
    }
}
