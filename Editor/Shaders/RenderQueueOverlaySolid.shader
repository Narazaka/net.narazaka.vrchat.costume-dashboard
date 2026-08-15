// 自分が最後の確保者であるピクセル、つまり同じ Render Queue の他メッシュと重なっていない
// ところを単色で塗る
Shader "Hidden/CostumeDashboard/RenderQueueOverlaySolid"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MeshTag ("Mesh Tag", Int) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Overlay" }

        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Back
            Blend SrcAlpha OneMinusSrcAlpha

            // 通過したピクセルを +1 して _MeshTag と一致しない値にする。こうしないと
            // 同一メッシュの自己重なり（指の前後など）でアルファ合成が重ねがけされて濃くなる。
            // +1 した値は次段の縞が「自分が塗った面」を見分ける印にもなる
            Stencil
            {
                Ref [_MeshTag]
                Comp Equal
                Pass IncrSat
            }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragSolid
            #include "RenderQueueOverlay.cginc"
            ENDCG
        }
    }
}
