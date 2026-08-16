using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using nadena.dev.ndmf.preview;
using UnityEditor;
using UnityEngine;

namespace Narazaka.VRChat.CostumeDashboard.Editor
{
    public static class RenderQueueOverlay
    {
        /// <summary>Render Queue グループごとに、この順で1枠ずつ消費する。
        /// 縞は全メッシュの単色を塗り終えた後でなければ上塗りされて見えないため、単色より後ろに置く</summary>
        static readonly string[] StageShaderNames =
        {
            "Hidden/CostumeDashboard/RenderQueueOverlayCoverage",
            "Hidden/CostumeDashboard/RenderQueueOverlaySolid",
            "Hidden/CostumeDashboard/RenderQueueOverlayStripe",
            "Hidden/CostumeDashboard/RenderQueueOverlayReset",
        };

        const int SolidStage = 1;

        /// <summary>アバター本体の描画（通常は 3000 以下）より後になるよう十分高い位置から始める</summary>
        const int OverlayQueueStart = 3500;

        /// <summary>塗りの不透明度。縞の隙間では元の見た目がそのまま見える。
        /// 変更しても色は再計算されないので、呼び出し側は続けて Invalidate すること</summary>
        public static float Opacity = 0.8f;

        static PreviewSession session;
        static IDisposable registration;
        static Renderer highlight;

        static Dictionary<Renderer, (Color Color, int QueueGroup, int StripeIndex)> overlays =
            new Dictionary<Renderer, (Color, int, int)>();

        public static bool Enabled => registration != null;

        public static void SetEnabled(bool value)
        {
            if (value == Enabled) return;
            if (value)
            {
                session = PreviewSession.Current;
                if (session == null)
                {
                    Debug.LogWarning("[Costume Dashboard] NDMF のプレビューが無効なため RQ可視化 を有効にできません（Tools > NDMF > Enable Previews）");
                    return;
                }
                registration = session.AddMutator(new SequencePoint(), new Filter());
            }
            else
            {
                registration.Dispose();
                registration = null;
                session = null;
            }
            SceneView.RepaintAll();
        }

        /// <summary>ハイライト対象。Scene View の再描画ごとに読まれるだけで、プレビューの再構築は起こさない</summary>
        public static Renderer Highlight
        {
            get => highlight;
            set
            {
                if (highlight == value) return;
                highlight = value;
                if (Enabled) SceneView.RepaintAll();
            }
        }

        /// <summary>対象アバターや Render Queue が変わったことを伝える。
        /// 色は MaterialSlotScanner / RenderQueueSetup から求めており ComputeContext の監視下に無いため、
        /// 変更は Dashboard 側から明示的に伝える必要がある。
        /// ForceRebuild は全プロキシを作り直すため、Dashboard がフォーカスを得るたびに呼ぶと
        /// 構築が終わる前に毎回破棄されて何も表示されない。実際に色が変わったときだけ呼ぶ</summary>
        public static void Invalidate(IReadOnlyList<GameObject> roots)
        {
            var next = BuildOverlays(roots ?? Array.Empty<GameObject>());
            if (Same(overlays, next)) return;
            overlays = next;
            if (Enabled) session.ForceRebuild();
        }

        static bool Same(
            Dictionary<Renderer, (Color Color, int QueueGroup, int StripeIndex)> a,
            Dictionary<Renderer, (Color Color, int QueueGroup, int StripeIndex)> b)
        {
            if (a.Count != b.Count) return false;
            foreach (var pair in a)
            {
                if (!b.TryGetValue(pair.Key, out var overlay) || !overlay.Equals(pair.Value)) return false;
            }
            return true;
        }

        /// <summary>対象レンダラーごとの、色・Render Queue グループ番号（同一 Render Queue なら同じ値）・
        /// 縞の位相用の通し番号</summary>
        public static Dictionary<Renderer, (Color Color, int QueueGroup, int StripeIndex)> BuildOverlays(IReadOnlyList<GameObject> roots)
        {
            var queues = new Dictionary<Renderer, int>();
            foreach (var root in roots)
            {
                if (root == null) continue;
                foreach (var slot in MaterialSlotScanner.Scan(root))
                {
                    if (slot.Renderer == null || queues.ContainsKey(slot.Renderer)) continue;
                    // NDMF のプロキシは SkinnedMeshRenderer / MeshRenderer しか扱えず、
                    // 非対応のレンダラー（ParticleSystemRenderer 等）が1つでも混ざると
                    // このフィルタのグループが全て破棄される
                    if (!(slot.Renderer is SkinnedMeshRenderer || slot.Renderer is MeshRenderer)) continue;
                    var summary = RenderQueueSetup.Summarize(slot.Renderer);
                    if (!summary.HasValue) continue;
                    queues[slot.Renderer] = summary.Queue;
                }
            }
            var overlays = new Dictionary<Renderer, (Color, int, int)>();
            if (queues.Count == 0) return overlays;

            var steps = queues.Values.Distinct().OrderBy(queue => queue).ToList();

            // プロキシの再構築で番号が入れ替わるとグループの同一性が崩れるため InstanceID 順で安定させる
            var ordered = queues.OrderBy(pair => pair.Key.GetInstanceID()).ToList();
            for (var i = 0; i < ordered.Count; i++)
            {
                var step = steps.IndexOf(ordered[i].Value);
                overlays[ordered[i].Key] = (QueueColor(step, steps.Count), step, i);
            }
            return overlays;
        }

        /// <summary>Render Queue の値そのものではなく、実際に使われている値の何段目かで配色する。
        /// 値の離れ方に意味は無く、1刻みで多数が集中していると値基準では色が潰れて区別できないため。
        /// 色相を一周させる虹色は順序として読めない（青と緑のどちらが上か直感が働かない）ため、
        /// 青→紫→赤の短い弧に色域を絞り、同時に明度も単調に上げて高低を二重に符号化する</summary>
        public static Color QueueColor(int step, int stepCount)
        {
            var t = stepCount > 1 ? (float)step / (stepCount - 1) : 0f;
            var color = Color.HSVToRGB(Mathf.Lerp(0.62f, 1f, t), 1f, Mathf.Lerp(0.5f, 1f, t));
            color.a = Opacity;
            return color;
        }

        /// <summary>メッシュごとに縞の位相をずらす。黄金比で散らすとどの2枚の組み合わせでも
        /// 位相が近くなりにくく、重なりが埋まって見える</summary>
        public static float StripePhase(int index) => index * 0.618f % 1f;

        /// <summary>ステンシルに載せるメッシュの識別値。単色パスが +1 した値を印として使うので、
        /// 隣のメッシュの識別値と衝突しないよう奇数だけを割り当てる（8bit なので 127 枚で巡回）</summary>
        public static int MeshTag(int index) => index % 127 * 2 + 1;

        class Filter : IRenderFilter
        {
            public ImmutableList<RenderGroup> GetTargetGroups(ComputeContext context)
            {
                return overlays
                    .Select(pair => RenderGroup.For(pair.Key).WithData(pair.Value))
                    .ToImmutableList();
            }

            public Task<IRenderFilterNode> Instantiate(RenderGroup group, IEnumerable<(Renderer, Renderer)> proxyPairs, ComputeContext context)
            {
                var shaders = StageShaderNames.Select(Shader.Find).ToArray();
                if (shaders.Any(s => s == null))
                {
                    Debug.LogError($"[Costume Dashboard] シェーダーが見つかりません: {string.Join(" / ", StageShaderNames)}");
                    return Task.FromResult<IRenderFilterNode>(Node.Empty);
                }

                var proxy = proxyPairs.Select(pair => pair.Item2).FirstOrDefault(p => p != null);
                var source = GetMesh(proxy);
                if (source == null) return Task.FromResult<IRenderFilterNode>(Node.Empty);

                // 元のマテリアルを残したまま色を重ねるには、同じ三角形をもう一度描く必要がある。
                // 段の数だけサブメッシュを複製して同じインデックスを持たせる
                // （頂点は共有するのでボーン・ブレンドシェイプはそのまま効く）
                var stageCount = shaders.Length;
                var subMeshCount = source.subMeshCount;
                var mesh = UnityEngine.Object.Instantiate(source);
                mesh.subMeshCount = subMeshCount * (stageCount + 1);
                for (var i = 0; i < subMeshCount; i++)
                {
                    var indices = source.GetIndices(i);
                    var topology = source.GetTopology(i);
                    for (var stage = 1; stage <= stageCount; stage++)
                    {
                        mesh.SetIndices(indices, topology, subMeshCount * stage + i, false);
                    }
                }

                var (color, queueGroup, meshIndex) = group.GetData<(Color, int, int)>();
                var queue = OverlayQueueStart + queueGroup * stageCount;
                var created = new Material[stageCount];
                for (var stage = 0; stage < stageCount; stage++)
                {
                    // 段ごとに必要なプロパティだけを持つので、無いものへの設定は警告になる
                    var material = new Material(shaders[stage]) { renderQueue = queue + stage };
                    if (material.HasProperty("_Color")) material.color = color;
                    if (material.HasProperty("_MeshTag")) material.SetInt("_MeshTag", MeshTag(meshIndex));
                    if (material.HasProperty("_SolidMark")) material.SetInt("_SolidMark", MeshTag(meshIndex) + 1);
                    if (material.HasProperty("_StripePhase")) material.SetFloat("_StripePhase", StripePhase(meshIndex));
                    created[stage] = material;
                }

                var proxyMaterials = proxy.sharedMaterials;
                var materials = new Material[subMeshCount * (stageCount + 1)];
                for (var i = 0; i < subMeshCount; i++)
                {
                    materials[i] = i < proxyMaterials.Length ? proxyMaterials[i] : null;
                    for (var stage = 0; stage < stageCount; stage++)
                    {
                        materials[subMeshCount * (stage + 1) + i] = created[stage];
                    }
                }

                return Task.FromResult<IRenderFilterNode>(new Node(mesh, created, materials, subMeshCount));
            }
        }

        static Mesh GetMesh(Renderer renderer)
        {
            if (renderer is SkinnedMeshRenderer skinned) return skinned.sharedMesh;
            var filter = renderer == null ? null : renderer.GetComponent<MeshFilter>();
            return filter == null ? null : filter.sharedMesh;
        }

        static void SetMesh(Renderer renderer, Mesh mesh)
        {
            if (renderer is SkinnedMeshRenderer skinned)
            {
                skinned.sharedMesh = mesh;
                return;
            }
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter != null) filter.sharedMesh = mesh;
        }

        class Node : IRenderFilterNode
        {
            public static readonly Node Empty = new Node(null, null, null, 0);

            static readonly MaterialPropertyBlock HighlightBlock = new MaterialPropertyBlock();

            readonly Mesh Mesh;
            readonly Material[] Created;
            readonly Material[] Materials;
            readonly int SubMeshCount;

            public Node(Mesh mesh, Material[] created, Material[] materials, int subMeshCount)
            {
                Mesh = mesh;
                Created = created;
                Materials = materials;
                SubMeshCount = subMeshCount;
            }

            public RenderAspects WhatChanged => RenderAspects.Mesh | RenderAspects.Material;

            public Task<IRenderFilterNode> Refresh(IEnumerable<(Renderer, Renderer)> proxyPairs, ComputeContext context, RenderAspects updatedAspects)
            {
                // 複製元のメッシュ・マテリアルが上流フィルタに差し替えられたら作り直す必要がある
                if ((updatedAspects & (RenderAspects.Mesh | RenderAspects.Material)) != 0) return Task.FromResult<IRenderFilterNode>(null);
                return Task.FromResult<IRenderFilterNode>(this);
            }

            public void OnFrame(Renderer original, Renderer proxy)
            {
                if (Mesh == null || proxy == null) return;

                SetMesh(proxy, Mesh);
                proxy.sharedMaterials = Materials;

                // 元のマテリアルにも効いてしまうため、単色を塗る段のスロットにだけ適用する
                var block = original != null && original == Highlight ? HighlightBlock : null;
                if (block != null) block.SetColor("_Color", new Color(1f, 1f, 1f, Opacity));
                var solidStart = SubMeshCount * (SolidStage + 1);
                for (var i = solidStart; i < solidStart + SubMeshCount; i++) proxy.SetPropertyBlock(block, i);
            }

            public void Dispose()
            {
                if (Mesh != null) UnityEngine.Object.DestroyImmediate(Mesh);
                if (Created == null) return;
                foreach (var material in Created) UnityEngine.Object.DestroyImmediate(material);
            }
        }
    }
}
