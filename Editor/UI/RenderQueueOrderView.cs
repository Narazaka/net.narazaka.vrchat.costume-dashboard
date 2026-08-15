using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Narazaka.VRChat.CostumeDashboard.Editor
{
    /// <summary>登録衣装のメッシュを実効 Render Queue 順に一列で並べ、ドラッグの並び順から
    /// Render Queue を振り直すビュー。グループごとに「同一RQ」を指定できる。
    /// 「適用」が書き換えてしまうため、素体など衣装以外のメッシュは対象に含めない</summary>
    public class RenderQueueOrderView : VisualElement
    {
        /// <summary>グループ見出し（Renderer == null）かメッシュ行。見出しは必ずグループの先頭に来る。
        /// items はレイヤーパネルと同じ表示順（上ほど高い Render Queue = 手前）で持ち、
        /// 先頭を最も低い Render Queue とする RenderQueueOrder との間で前後を反転する</summary>
        class Item
        {
            public Renderer Renderer;
            public bool SameQueue;
            public bool IsHeader => Renderer == null;
        }

        public int Start = 2460;
        public int GroupStep = 10;
        public int InnerStep = 1;
        /// <summary>刻みの設定変更時。ウィンドウ側で SerializeField へ永続化する</summary>
        public Action StateChanged;
        /// <summary>適用後。ウィンドウ側の再スキャンとオーバーレイ更新に使う</summary>
        public Action Applied;

        readonly ListView list;
        readonly Label statusLabel;
        readonly List<Item> items = new List<Item>();
        readonly HashSet<Renderer> expanded = new HashSet<Renderer>();
        List<GameObject> costumeRoots = new List<GameObject>();

        public RenderQueueOrderView()
        {
            var toolbar = new VisualElement { style = { flexDirection = FlexDirection.Row, flexShrink = 0, flexWrap = Wrap.Wrap } };
            toolbar.Add(MakeStepField("開始値", () => Start, v => Start = v, "先頭グループの先頭メッシュに割り当てる Render Queue"));
            toolbar.Add(MakeStepField("グループ間", () => GroupStep, v => GroupStep = v, "グループの先頭どうしの間隔。既存 Render Queue からグループを復元する際の判定にも使う"));
            toolbar.Add(MakeStepField("グループ内", () => InnerStep, v => InnerStep = v, "グループ内のメッシュどうしの間隔。「同一RQ」のグループでは使わない"));
            toolbar.Add(new Button(GroupSelection) { text = "選択を同一RQに", tooltip = "選択したメッシュを1つのグループに集めて同一 Render Queue にする。重ならない位置にあるメッシュは前後関係を決める必要がないのでまとめられる" });
            toolbar.Add(new Button(SplitAtSelection) { text = "グループを分割", tooltip = "選択行から新しいグループを始める" });
            toolbar.Add(new Button(Restore) { text = "復元", tooltip = "現在の Render Queue から並びとグループを組み直す（編集中の並びは破棄される）" });
            toolbar.Add(new Button(Apply) { text = "適用", tooltip = "並び順から Render Queue を振り直す。スロット個別指定はワイルドカードより優先されるので残る" });
            Add(toolbar);

            statusLabel = new Label { style = { flexShrink = 0, marginLeft = 4, marginBottom = 2 } };
            Add(statusLabel);

            list = new ListView
            {
                fixedItemHeight = 22,
                virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight,
                selectionType = SelectionType.Multiple,
                reorderable = true,
                reorderMode = ListViewReorderMode.Animated,
                showBorder = true,
                makeItem = () => new VisualElement(),
                bindItem = BindItem,
                itemsSource = items,
            };
            list.selectionChanged += _ => RenderQueueOverlay.Highlight = SelectedRenderers().FirstOrDefault();
            list.style.flexGrow = 1;
            Add(list);
        }

        VisualElement MakeStepField(string label, Func<int> get, Action<int> set, string tooltip)
        {
            var field = new IntegerField(label) { value = get(), tooltip = tooltip, style = { width = 120, flexShrink = 0 } };
            field.labelElement.style.minWidth = 56;
            field.RegisterValueChangedCallback(ev =>
            {
                set(ev.newValue);
                if (StateChanged != null) StateChanged();
            });
            return field;
        }

        public void Refresh(List<GameObject> roots)
        {
            costumeRoots = roots ?? new List<GameObject>();
            Restore();
        }

        /// <summary>対象メッシュの増減に追従する。編集中の並びはユーザーの作業内容なので、
        /// 消えたメッシュの行を落とすだけに留める。増えた場合は挿す位置を決められないので組み直す</summary>
        public void Reconcile()
        {
            var alive = new HashSet<Renderer>(Collect().Select(entry => entry.Renderer));
            var listed = items.Where(item => !item.IsHeader && item.Renderer != null).Select(item => item.Renderer);
            if (alive.Except(listed).Any())
            {
                Restore();
                return;
            }
            if (items.RemoveAll(item => !item.IsHeader && (item.Renderer == null || !alive.Contains(item.Renderer))) == 0) return;
            Rebuild();
        }

        /// <summary>現在の Render Queue から並びとグループを組み直す</summary>
        void Restore()
        {
            items.Clear();
            foreach (var group in Enumerable.Reverse(RenderQueueOrder.RestoreGroups(Collect(), GroupStep)))
            {
                items.Add(new Item { SameQueue = group.SameQueue });
                foreach (var renderer in Enumerable.Reverse(group.Members)) items.Add(new Item { Renderer = renderer });
            }
            Rebuild();
        }

        List<(Renderer Renderer, int Queue)> Collect()
        {
            var entries = new List<(Renderer, int)>();
            var seen = new HashSet<Renderer>();
            foreach (var root in costumeRoots)
            {
                if (root == null) continue;
                foreach (var slot in MaterialSlotScanner.Scan(root))
                {
                    if (slot.Renderer == null || !seen.Add(slot.Renderer)) continue;
                    var summary = RenderQueueSetup.Summarize(slot.Renderer);
                    if (!summary.HasValue) continue;
                    entries.Add((slot.Renderer, summary.Queue));
                }
            }
            return entries;
        }

        IEnumerable<Renderer> SelectedRenderers() => list.selectedIndices
            .OrderBy(index => index)
            .Select(index => items[index])
            .Where(item => !item.IsHeader && item.Renderer != null)
            .Select(item => item.Renderer);

        void GroupSelection()
        {
            var indices = list.selectedIndices.OrderBy(index => index).ToList();
            var selected = indices.Select(index => items[index]).Where(item => !item.IsHeader).ToList();
            if (selected.Count < 2)
            {
                statusLabel.text = "2つ以上のメッシュを選択してください";
                return;
            }

            // 先頭の選択行より上は選択されていないので、取り除いても位置がずれない
            var insertAt = indices.First();
            items.RemoveAll(selected.Contains);

            // 後続を巻き込まないよう、まとめたグループの直後は別グループにする
            if (insertAt < items.Count && !items[insertAt].IsHeader) items.Insert(insertAt, new Item());
            items.InsertRange(insertAt, new[] { new Item { SameQueue = true } }.Concat(selected));
            Rebuild();
        }

        void SplitAtSelection()
        {
            var index = list.selectedIndices.OrderBy(i => i).FirstOrDefault(i => !items[i].IsHeader);
            if (list.selectedIndices.Count() == 0 || items[index].IsHeader) return;
            items.Insert(index, new Item());
            Rebuild();
        }

        /// <summary>先頭は必ず見出しで、見出しが連続する（＝空のグループ）状態は残さない</summary>
        void Rebuild()
        {
            if (items.Count > 0 && !items[0].IsHeader) items.Insert(0, new Item());
            for (var i = items.Count - 1; i >= 0; i--)
            {
                if (!items[i].IsHeader) continue;
                if (i == items.Count - 1 || items[i + 1].IsHeader) items.RemoveAt(i);
            }
            UpdateStatus();
            list.Rebuild();
        }

        void UpdateStatus()
        {
            var meshes = items.Count(item => !item.IsHeader);
            var groups = items.Count(item => item.IsHeader);
            statusLabel.text = $"登録衣装 {meshes} メッシュ / {groups} グループ（上ほど高い Render Queue = 手前）";
        }

        void Apply()
        {
            var groups = new List<RenderQueueOrder.Group>();
            foreach (var item in items)
            {
                if (item.IsHeader)
                {
                    groups.Add(new RenderQueueOrder.Group { SameQueue = item.SameQueue });
                    continue;
                }
                if (item.Renderer != null && groups.Count > 0) groups[groups.Count - 1].Members.Add(item.Renderer);
            }
            groups.Reverse();
            foreach (var group in groups) group.Members.Reverse();

            foreach (var pair in RenderQueueOrder.Assign(groups, Start, GroupStep, InnerStep))
            {
                // ワイルドカードとして設定する。スロット個別指定はこれより優先されるので、
                // 折りたたみで入れた上書きは並び替えの適用では消えない
                RenderQueueSetup.Set(pair.Key, -1, pair.Value);
            }

            Restore();
            if (Applied != null) Applied();
        }

        void BindItem(VisualElement element, int index)
        {
            element.Clear();
            var item = items[index];
            if (item.IsHeader)
            {
                BindHeader(element, item, index);
                return;
            }
            if (item.Renderer == null) return;

            var header = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
            var renderer = item.Renderer;

            var isExpanded = expanded.Contains(renderer);
            var foldout = new Button(() =>
            {
                if (!expanded.Add(renderer)) expanded.Remove(renderer);
                list.RefreshItem(index);
            })
            { text = isExpanded ? "▼" : "▶", tooltip = "マテリアルスロットごとの個別指定", style = { width = 22, flexShrink = 0 } };
            header.Add(foldout);

            header.Add(new Label(renderer.name + DisplayNames.RendererKindSuffix(renderer)) { style = { flexGrow = 1 } });

            var summary = RenderQueueSetup.Summarize(renderer);
            var text = summary.Mixed ? "混在" : summary.AnySource ? $"{summary.Queue}*" : summary.Queue.ToString();
            header.Add(new Label(text) { style = { width = 60, unityTextAlign = TextAnchor.MiddleRight, flexShrink = 0 } });
            element.Add(header);

            if (isExpanded) AddSlotRows(element, renderer);
        }

        void BindHeader(VisualElement element, Item item, int index)
        {
            var row = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    alignItems = Align.Center,
                    backgroundColor = new StyleColor(new Color(0.32f, 0.27f, 0.38f, 0.35f)),
                },
            };
            // 番号は Render Queue の低い方＝下から数える（表示は上ほど手前なので上から数えると逆になる）
            var number = items.Count(item => item.IsHeader) - items.Take(index + 1).Count(item => item.IsHeader) + 1;
            row.Add(new Label($"グループ {number}") { style = { flexGrow = 1, marginLeft = 4 } });

            var sameQueue = new Toggle { text = "同一RQ", value = item.SameQueue, tooltip = "グループ内を刻まず全員を同じ Render Queue にする" };
            sameQueue.RegisterValueChangedCallback(ev => item.SameQueue = ev.newValue);
            sameQueue.style.flexShrink = 0;
            row.Add(sameQueue);

            // 先頭の見出しを消すと最初のグループが無くなるので消させない
            if (index > 0)
            {
                row.Add(new Button(() => { items.RemoveAt(index); Rebuild(); })
                { text = "×", tooltip = "上のグループと結合する", style = { width = 22, flexShrink = 0 } });
            }
            element.Add(row);
        }

        void AddSlotRows(VisualElement element, Renderer renderer)
        {
            var materials = renderer.sharedMaterials;
            for (var i = 0; i < materials.Length; i++)
            {
                var slotIndex = i;
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginLeft = 26 } };
                row.Add(new Label($"[{slotIndex}] {(materials[slotIndex] == null ? "(なし)" : materials[slotIndex].name)}") { style = { flexGrow = 1 } });

                var queue = RenderQueueSetup.EffectiveQueue(renderer, slotIndex, out var source);
                var field = new IntegerField { value = queue, style = { width = 60, flexShrink = 0 } };
                field.tooltip = source != null
                    ? "このスロットの個別指定。0 で削除しメッシュ全体の設定に戻す"
                    : "メッシュ全体の設定に従っている。値を入れるとこのスロットだけ個別指定になる";
                field.RegisterValueChangedCallback(ev =>
                {
                    if (ev.newValue == 0)
                    {
                        RenderQueueSetup.EffectiveQueue(renderer, slotIndex, out var existing);
                        if (existing != null && existing.MaterialIndex == slotIndex) RenderQueueSetup.Remove(existing);
                    }
                    else
                    {
                        RenderQueueSetup.Set(renderer, slotIndex, ev.newValue);
                    }
                    if (Applied != null) Applied();
                });
                row.Add(field);
                element.Add(row);
            }
        }
    }
}
