// 自分が覆っているのに最後の確保者が別メッシュだったピクセル、つまり同じ Render Queue の
// 他メッシュと重なっているところに縞を重ねる。
// 単色を塗り終えた後に描く必要があるため、Solid より大きい Render Queue に置く
Shader "Hidden/CostumeDashboard/RenderQueueOverlayStripe"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _SolidMark ("Solid Mark", Int) = 2
        _StripePhase ("Stripe Phase", Float) = 0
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

            // 自分が単色を塗った印（_SolidMark）が付いていないピクセル = 他メッシュに
            // 確保されたところにだけ縞を出す。通過時に印を書くので自己重なりでは重ねがけしない
            Stencil
            {
                Ref [_SolidMark]
                Comp NotEqual
                Pass Replace
            }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragStripe
            #include "RenderQueueOverlay.cginc"
            ENDCG
        }
    }
}
