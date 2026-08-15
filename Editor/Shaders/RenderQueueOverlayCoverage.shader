// 同じ Render Queue グループの中で「そのピクセルを最後に確保したメッシュ」をステンシルに
// 記録するだけのシェーダー。色は書かない。
// テストが弾く値を自分で書き込むため、同一メッシュが同じピクセルを二度覆っても二度目は
// 作用しない（襞や二重構造の自己重なりを重なりとして数えないための肝）
Shader "Hidden/CostumeDashboard/RenderQueueOverlayCoverage"
{
    Properties
    {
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
            ColorMask 0

            Stencil
            {
                Ref [_MeshTag]
                Comp NotEqual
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
