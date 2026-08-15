using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Narazaka.VRChat.CostumeDashboard.Editor
{
    /// <summary>登録衣装のメッシュを実効 Render Queue 順に一列で並べ、ドラッグの並び順から
    /// Render Queue を振り直すビュー。区切りで分けたグループごとに値の刻みを変えられる。
    /// 「適用」が書き換えてしまうため、素体など衣装以外のメッシュは対象に含めない</summary>
    public class RenderQueueOrderView : VisualElement
    {
        class Item
        {
            public Renderer Renderer;
            public bool IsSeparator => Renderer == null;
        }

        public int Start = 2000;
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
            toolbar.Add(MakeStepField("グループ内", () => InnerStep, v => InnerStep = v, "グループ内のメッシュどうしの間隔。0 にするとグループ全体が同一 Render Queue になる"));
            toolbar.Add(new Button(InsertSeparator) { text = "区切りを挿入", tooltip = "選択行の下にグループの区切りを入れる" });
            toolbar.Add(new Button(Restore) { text = "復元", tooltip = "現在の Render Queue から並びとグループを組み直す（編集中の並びは破棄される）" });
            toolbar.Add(new Button(Apply) { text = "適用", tooltip = "並び順から Render Queue を振り直す。スロット個別指定はワイルドカードより優先されるので残る" });
            Add(toolbar);

            statusLabel = new Label { style = { flexShrink = 0, marginLeft = 4, marginBottom = 2 } };
            Add(statusLabel);

            list = new ListView
            {
                fixedItemHeight = 22,
                virtualizationMethod = CollectionVirtualizationMethod.DynamicHeight,
                selectionType = SelectionType.Single,
                reorderable = true,
                reorderMode = ListViewReorderMode.Animated,
                showBorder = true,
                makeItem = () => new VisualElement(),
                bindItem = BindItem,
                itemsSource = items,
            };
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
            var listed = items.Where(item => !item.IsSeparator && item.Renderer != null).Select(item => item.Renderer);
            if (alive.Except(listed).Any())
            {
                Restore();
                return;
            }
            if (items.RemoveAll(item => !item.IsSeparator && (item.Renderer == null || !alive.Contains(item.Renderer))) == 0) return;
            UpdateStatus();
            list.Rebuild();
        }

        /// <summary>現在の Render Queue から並びとグループを組み直す</summary>
        void Restore()
        {
            items.Clear();
            var groups = RenderQueueOrder.RestoreGroups(Collect(), GroupStep);
            for (var i = 0; i < groups.Count; i++)
            {
                if (i > 0) items.Add(new Item());
                foreach (var renderer in groups[i]) items.Add(new Item { Renderer = renderer });
            }
            UpdateStatus();
            list.Rebuild();
        }

        void UpdateStatus()
        {
            var meshes = 0;
            var groups = 0;
            var inGroup = false;
            foreach (var item in items)
            {
                if (item.IsSeparator)
                {
                    inGroup = false;
                    continue;
                }
                meshes++;
                if (!inGroup)
                {
                    groups++;
                    inGroup = true;
                }
            }
            statusLabel.text = $"登録衣装 {meshes} メッシュ / {groups} グループ（上ほど低い Render Queue = 奥）";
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

        void InsertSeparator()
        {
            var index = list.selectedIndex;
            items.Insert(index < 0 ? items.Count : index + 1, new Item());
            list.Rebuild();
        }

        void Apply()
        {
            var groups = new List<List<Renderer>>();
            var current = new List<Renderer>();
            foreach (var item in items)
            {
                if (item.IsSeparator)
                {
                    if (current.Count > 0) groups.Add(current);
                    current = new List<Renderer>();
                    continue;
                }
                if (item.Renderer != null) current.Add(item.Renderer);
            }
            if (current.Count > 0) groups.Add(current);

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
            if (item.IsSeparator)
            {
                BindSeparator(element, index);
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
            { text = isExpanded ? "▼" : "▶", style = { width = 22, flexShrink = 0 } };
            foldout.tooltip = "マテリアルスロットごとの個別指定";
            header.Add(foldout);

            var name = new Label(renderer.name + DisplayNames.RendererKindSuffix(renderer)) { style = { flexGrow = 1 } };
            header.Add(name);

            var summary = RenderQueueSetup.Summarize(renderer);
            var text = summary.Mixed ? "混在" : summary.AnySource ? $"{summary.Queue}*" : summary.Queue.ToString();
            header.Add(new Label(text) { style = { width = 60, unityTextAlign = TextAnchor.MiddleRight, flexShrink = 0 } });
            element.Add(header);

            if (isExpanded) AddSlotRows(element, renderer);
        }

        void BindSeparator(VisualElement element, int index)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
            var line = new Label("──────── グループ区切り ────────")
            {
                style = { flexGrow = 1, unityTextAlign = TextAnchor.MiddleCenter, color = new StyleColor(new Color(0.6f, 0.6f, 0.7f)) },
            };
            row.Add(line);
            row.Add(new Button(() => { items.RemoveAt(index); list.Rebuild(); }) { text = "×", style = { width = 22, flexShrink = 0 } });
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
