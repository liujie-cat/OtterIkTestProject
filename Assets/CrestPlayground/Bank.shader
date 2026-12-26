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
                float3 c = i.tint * lerp(.65,1,smoothstep(-1.2,.01,i.p.y));
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
