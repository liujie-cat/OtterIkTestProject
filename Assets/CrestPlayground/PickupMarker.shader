Shader "Otter/Pickup Marker"
{
    Properties { _Style ("Style", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+40" }
        Pass
        {
            ZWrite Off Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Style;
            CBUFFER_END
            struct Varyings { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            Varyings Vert(float3 vertex:POSITION, float2 uv:TEXCOORD0)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(vertex);
                o.uv = uv - .5;
                return o;
            }
            half4 Frag(Varyings i):SV_TARGET
            {
                float r = length(i.uv);
                float aa = max(.0001, fwidth(r));
                if (_Style == 4 || _Style == 5)
                {
                    float t = i.uv.x + .5;
                    float d = abs(i.uv.y);
                    if (_Style == 5)
                        return half4(1,.92,.59, t * .9 * (1-smoothstep(.03,.45,d/max(.1,t))));
                    float dash = abs(frac(t * 12) - .5);
                    float core = 1 - smoothstep(.12,.29,d);
                    return half4(lerp(float3(.02,.15,.19), float3(1,.98,.71), core),
                        (1-smoothstep(.24,.36,dash)) * (1-smoothstep(.31,.49,d)) * (.5+.5*core));
                }
                if (_Style >= 3)
                {
                    float angle = atan2(i.uv.y,i.uv.x);
                    float ring = abs(r - .348);
                    float3 accent = _Style == 6 ? float3(1,.19,.07) : float3(1,.71,.09);
                    if (_Style == 7)
                        return half4(accent, (.4+.52*saturate(2*cos(angle-_Time.y*6))) *
                            (1-smoothstep(.017,.017+aa,ring)));
                    float mark = min(ring, max(0,r-.062));
                    float halo = 1-smoothstep(.044,.044+aa,mark);
                    float edge = 1-smoothstep(.021,.021+aa,mark);
                    return half4(lerp(float3(.08,.15,.13), lerp(accent,float3(1,1,.87),edge*.5), edge),
                        max(halo*.95, .22*(1-smoothstep(.3,.35,r))));
                }
                if (_Style == 1)
                {
                    float d = abs(r - .46) / aa;
                    float dash = abs(frac(atan2(i.uv.y, i.uv.x) * (84 / TWO_PI)) - .5);
                    float core = 1 - smoothstep(.45, 1.32, d);
                    return half4(lerp(float3(.01,.22,.25), float3(.7,1,.92), core),
                        (1-smoothstep(.26,.31,dash)) * (1-smoothstep(1.1,2.25,d)) * (.38+.56*core));
                }
                float ring = abs(r - .34);
                float core = 1 - smoothstep(.025, .025 + aa, ring);
                float halo = 1 - smoothstep(.02,.155,ring);
                float3 color = _Style > 1 ? float3(1,.77,.19) : float3(.18,1,.78);
                return half4(lerp(color, float3(1,.99,.82), core*.82), max(core, halo*.64));
            }
            ENDHLSL
        }
    }
}
