Shader "Otter/Study/Paper Tufts"
{
    Properties { _Flow("Pressure and loft",Vector)=(0.05,0.05,0.05,1) }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest"}
        Pass
        {
            Tags {"LightMode"="UniversalForwardOnly"}
            Cull Off
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Flow;
            CBUFFER_END
            struct Card { float4 vertex:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; };
            struct Interpolants {
                float4 pos:SV_POSITION;
                float3 uv:TEXCOORD0;
                float3 n:TEXCOORD1;
                float4 shadow:TEXCOORD2;
                float3 world:TEXCOORD3;
            };
            Interpolants vert(Card a)
            {
                Interpolants o;
                float loft=saturate(.65+.35*_Flow.w);
                float press=saturate(_Flow.x);
                // A dry card only clears the cheek at its tips. Tuck them toward
                // the skin under pressure, keeping the attached edge stationary.
                float settle=1-loft*(1-press);
                VertexPositionInputs vp=GetVertexPositionInputs(a.vertex.xyz);
                o.n=TransformObjectToWorldNormal(a.n);
                vp.positionWS-=o.n*(.009*settle*a.uv.x*a.uv.x);
                vp.positionCS=TransformWorldToHClip(vp.positionWS);
                o.pos=vp.positionCS;
                o.shadow=GetShadowCoord(vp);
                o.world=vp.positionWS;
                o.uv=float3(a.uv,ComputeFogFactor(o.pos.z));
                return o;
            }
            float tip(float v,float center,float length,float width)
            {
                float side=(v-center)/width;
                return length-abs(side)*(.34+.19*abs(side))+.09*side;
            }
            half4 frag(Interpolants i):SV_Target
            {
                float u=i.uv.x,v=i.uv.y;
                // Three overlapping paper points cut out of one quad. No
                // per-strand noise or alpha texture. Narrow the tips in flow.
                float edge=max(tip(v,.26,.795,.275),max(tip(v,.53,.958,.275),tip(v,.78,.836,.25)));
                clip(edge-u-.12*_Flow.x);
                Light key=GetMainLight(i.shadow);
                float3 n=normalize(i.n);
                float nl=dot(n,key.direction);
                float day=lerp(smoothstep(-.12,.07,nl),saturate(.5+.5*nl),.38)*key.shadowAttenuation;
                float3 light=lerp(float3(.54,.56,.63),float3(1,.94,.86),day);
                light+=smoothstep(.56,.85,nl)*float3(.15,.145,.13);
                light*=.88+.12*smoothstep(.09,.61,dot(n,GetWorldSpaceNormalizeViewDir(i.world)));
                float3 colour=lerp(float3(.757,.68,.563),float3(.86,.79,.68),smoothstep(.40,.94,u));
                return half4(MixFog(colour*light*lerp(1.0.xxx,key.color,.44),i.uv.z),1);
            }
            ENDHLSL
        }
    }
}
