Shader "Beaver Animated/Clearing"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Background" }
        Pass
        {
            Cull Off ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float3 _Anchor, _Left, _Right, _Forward;
            struct V {float4 pos:SV_POSITION;float3 world:TEXCOORD0;float2 uv:TEXCOORD1;};
            V vert(float3 p:POSITION,float2 uv:TEXCOORD0)
            {
                V o;
                o.world=TransformObjectToWorld(p);
                o.pos=TransformWorldToHClip(o.world);
                o.uv=uv;
                return o;
            }
            float hash(float2 x){float3 q=frac(x.xyx*.1031);q+=dot(q,q.yzx+33.33);return frac((q.x+q.y)*q.z);}
            float2 local(float2 x){
                return float2(dot(x,float2(_Forward.z,-_Forward.x)),dot(x,_Forward.xz));
            }
            float contact(float3 foot,float2 p){
                float2 toe=local(p-foot.xz)*float2(13,6.5);
                return exp(-dot(toe,toe)-max(0,foot.y-_Anchor.y-.03)*14);
            }
            float fleck(float2 uv)
            {
                float2 cell=floor(uv);
                float2 f=frac(uv)-.24-.52*float2(hash(cell),hash(cell+14.48));
                return (.1+.9*hash(cell+16.3))*(1-smoothstep(.06,.38,length(f)));
            }
            half4 frag(V i):SV_Target
            {
                float2 uv=(i.uv-.5)*float2(3.8,1.9)+.5;
                float falloff=saturate(1-.46*dot(uv-.5,uv-.5));
                float3 c=lerp(float3(.093,.145,.095),float3(.385,.449,.287),smoothstep(.08,.95,uv.y));
                float d=length(uv-float2(.42,1));
                c+=float3(.36,.286,.158)*exp(-3*d*d);
                c+=float3(.19,.152,.061)*smoothstep(.25,.97,uv.y)*(fleck(uv*9)+.62*fleck(uv*18+3));
                float3 ray=normalize(i.world-_WorldSpaceCameraPos);
                float dist=(_WorldSpaceCameraPos.y-_Anchor.y)/max(.001,-ray.y);
                float2 p=(_WorldSpaceCameraPos+ray*dist).xz;
                float2 g=local(p-_Anchor.xz)*float2(3.6,1.85);
                float r=dot(g,g);
                float shadow=.49*exp(-1.4*r)+.33*max(contact(_Left,p),contact(_Right,p));
                c=lerp(c,float3(.32,.323,.186),.83*(1-smoothstep(.12,.48,uv.y)));
                return half4(c*falloff*(1-shadow),1);
            }
            ENDHLSL
        }
    }
}
