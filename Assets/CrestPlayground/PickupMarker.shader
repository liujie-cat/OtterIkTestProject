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
            Varyings Vert(float3 vertex:POSITION)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(vertex);
                o.uv = vertex.xy;
                return o;
            }
            half4 Frag(Varyings i):SV_TARGET
            {
                float r = length(i.uv);
                float aa = max(.0001, fwidth(r));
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
