#ifndef COSTUME_DASHBOARD_RENDER_QUEUE_OVERLAY_INCLUDED
#define COSTUME_DASHBOARD_RENDER_QUEUE_OVERLAY_INCLUDED

#include "UnityCG.cginc"

#define STRIPE_PERIOD 10.0
#define STRIPE_SHADE 0.3

struct appdata { float4 vertex : POSITION; };
struct v2f { float4 pos : SV_POSITION; };

fixed4 _Color;
float _StripePhase;

v2f vert(appdata v)
{
    v2f o;
    o.pos = UnityObjectToClipPos(v.vertex);
    return o;
}

fixed4 fragSolid(v2f i) : SV_Target
{
    return _Color;
}

// 重なりの相手も同じ色なので、暗くした縞にして単色の面と区別できるようにする
fixed4 fragStripe(v2f i) : SV_Target
{
    float stripe = frac((i.pos.x + i.pos.y) / STRIPE_PERIOD + _StripePhase);
    clip(0.5 - stripe);
    return fixed4(_Color.rgb * STRIPE_SHADE, _Color.a);
}

#endif
