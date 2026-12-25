Shader "Otter/Riverbank"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            struct Varyings { float4 pos:SV_POSITION; float3 p:TEXCOORD0; float3 tint:COLOR; };
            Varyings Vert(float3 pos:POSITION, float4 tint:COLOR)
            {
                Varyings o;
                o.p = TransformObjectToWorld(pos);
                o.pos = TransformWorldToHClip(o.p);
                o.tint = SRGBToLinear(tint.rgb);
                return o;
            }
            half4 Frag(Varyings i):SV_TARGET
            {
                float2 p = i.p.xz;
                float light = sin(p.x*5+p.y*4)+sin(p.y*8-p.x*3)+sin(p.x*14+p.y*12);
                float glow = .78 + .28*smoothstep(-.6,.2,light) + .17*smoothstep(1.2,1.6,light);
                float3 c = i.tint * glow * lerp(.72,1.15,smoothstep(-.02,.25,i.p.y));
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
