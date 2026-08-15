// 自分の Render Queue グループが触れたピクセルのステンシルを 0 に戻すだけのシェーダー。
// ステンシルは1枚しかないため、グループごとに Render Queue をずらして順に処理し、
// 各グループが後始末をすることで、次のグループが常に 0 から数え始められるようにする
Shader "Hidden/CostumeDashboard/RenderQueueOverlayReset"
{
    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Overlay" }

        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Back
            ColorMask 0

            Stencil
            {
                Ref 0
                Comp Always
                Pass Replace
            }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target { return 0; }
            ENDCG
        }
    }
}
