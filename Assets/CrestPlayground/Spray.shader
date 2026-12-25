Shader "Otter/River Spray"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" }
        Pass
        {
            ZWrite Off Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Varyings { float4 pos:SV_POSITION; float4 data:TEXCOORD0; };
            Varyings Vert(float3 vertex:POSITION, float4 corner:TEXCOORD0)
            {
                Varyings o;
                float3 view = TransformWorldToView(TransformObjectToWorld(vertex));
                if (corner.z > 2.5)
                {
                    o.pos = mul(UNITY_MATRIX_P,float4(view,1));
                    o.data = corner;
                    return o;
                }
                float aspect = corner.z < .5 ? 1.18 : corner.z > 1.5 ? 1 : .55;
                view.xy += corner.xy * float2(1,aspect);
                o.pos = mul(UNITY_MATRIX_P,float4(view,1));
                o.data = float4(sign(corner.xy), corner.zw);
                return o;
            }
            half4 Frag(Varyings i):SV_TARGET
            {
                float2 uv = i.data.xy;
                if (i.data.z > 2.5)
                {
                    float edge = abs(uv.x);
                    float glow = 1 - smoothstep(.18,1,edge);
                    return half4(lerp(float3(.1,.8,.95),float3(.87,1,.98),glow*glow),glow*i.data.w);
                }
                float radius = length(uv);
                float alpha = 1 - smoothstep(.78,1,radius);
                float sparkle = 1 - smoothstep(.16,.42,length(uv-float2(-.36,.43)));
                float3 tint = float3(.87,1,.97);
                if (i.data.z > 1.5)
                {
                    alpha *= saturate(.13 + .74*smoothstep(.46,.75,radius) + sparkle);
                    tint = lerp(float3(.29,.94,1),1,saturate(sparkle+uv.y));
                }
                else
                {
                    // Translucent flecks with a small, brighter edge on the lit side.
                    float foam = step(.5,i.data.z);
                    alpha *= lerp(.72,.49,foam) * (.8 + .32*sparkle);
                    tint = lerp(tint,float3(.59,.93,.92),foam * saturate(.7-uv.y));
                }
                return half4(tint, alpha * i.data.w);
            }
            ENDHLSL
        }
    }
}
