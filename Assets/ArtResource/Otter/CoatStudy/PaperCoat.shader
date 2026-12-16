Shader "Otter/Study/Paper Coat"
{
    Properties
    {
        _BaseMap("Coat and face atlas", 2D) = "white" {}
        [NoScaleOffset] _FurBasis("Linear mean and three signed modes", 2D) = "gray" {}
        _Mark("Lock contrast", Range(0, 2)) = 1.10
        _Sheen("Ribbon highlight", Range(0, 2)) = 0.95
        _Flow("Pressure at chest, ribs and rump, fluff", Vector) = (0.08,0.06,0.04,0.75)
        _Drift("Chest, ribs and rump drift, pulse progress", Vector) = (0,0,0,0)
        [HideInInspector] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry"}
        Pass
        {
            Tags {"LightMode"="UniversalForwardOnly"}
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "CoatFit.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_FurBasis); SAMPLER(sampler_FurBasis);
            CBUFFER_START(UnityPerMaterial)
                float4 _Flow, _Drift;
                float _Mark, _Sheen;
            CBUFFER_END
            struct InData {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 paint : TEXCOORD0;
                float2 coat : TEXCOORD1;
                float2 mask : TEXCOORD2;
            };
            struct OutData {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 n : TEXCOORD1;
                float4 uv : TEXCOORD2;
                float4 mode : TEXCOORD3;
                float4 state : TEXCOORD4;
                float4 shadow : TEXCOORD5;
            };
            OutData vert(InData a) {
                OutData o;
                VertexPositionInputs vp = GetVertexPositionInputs(a.vertex.xyz);
                o.pos=vp.positionCS;
                o.world=vp.positionWS;
                o.n=TransformObjectToWorldNormal(a.normal);
                o.shadow=GetShadowCoord(vp);
                float t=saturate((a.coat.x-.09)*1.28);
                float3 span=float3((1-t)*(1-t), 2*t*(1-t), t*t);
                float p=saturate(dot(span,_Flow.xyz));
                float s=clamp(dot(span,_Drift.xyz)*(2*a.mask.y-1),-1,1);
                float f=clamp(_Flow.w,-1,1);
                // Advection happens in the bind-space chart, independent of world motion.
                float2 flow=float2(-.014*p,.019*s)*a.mask.x;
                o.uv=float4(a.paint,a.coat+flow);
                o.mode=float4(CoatWeights(p,s,f),a.mask.x);
                o.state=float4(p,s,a.coat.y,ComputeFogFactor(o.pos.z));
                return o;
            }
            half4 frag(OutData i):SV_Target {
                float4 tex=SAMPLE_TEXTURE2D(_FurBasis,sampler_FurBasis,i.uv.zw);
                float ink=(tex.r-128.0/255.0)/1.45+dot((tex.gba*255.0-128.0)/127.0,i.mode.xyz);
                ink*=_Mark;
                float cover=saturate(i.mode.w);
                // Feather just the edge of the bib using the existing palette ramp.
                float2 colourUV=i.uv.xy;
                float bib=smoothstep(.235,.31,colourUV.x)*(1-smoothstep(.355,.46,colourUV.x));
                colourUV.x+=.26*ink*bib*cover;
                float3 paint=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,colourUV).rgb;
                float p=i.state.x;
                float3 n=normalize(i.n);
                float3 v=GetWorldSpaceNormalizeViewDir(i.world);
                Light key=GetMainLight(i.shadow);
                float3 h=SafeNormalize(v+key.direction);
                // Derive the comb direction on the deformed surface, independently
                // of the colour atlas, which uses zero-area UVs on the torso.
                float2 dx=ddx(i.uv.zw),dy=ddy(i.uv.zw);
                float orient=dx.x*dy.y-dy.x*dx.y<0 ? -1 : 1;
                float3 t=(ddx(i.world)*dy.y-ddy(i.world)*dx.y)*orient;
                t=SafeNormalize((t-n*dot(t,n))*1e6);
                float3 comb=SafeNormalize(t+.29*i.state.y*orient*cross(n,t)+(.31-.24*p)*n);
                float nl=dot(n,key.direction);
                float day=lerp(smoothstep(-.12,.07,nl+ink*cover*.24),saturate(.5+.5*nl),.38)*key.shadowAttenuation;
                float wash=smoothstep(.56,.85,nl+ink*cover*.36);
                float3 lighting=lerp(float3(.54,.56,.63),float3(1,.94,.86),day);
                lighting+=wash*float3(.15,.145,.13);
                lighting*=.88+.12*smoothstep(.09,.61,dot(n,v));
                float3 rgb=paint*lighting*lerp(1.0.xxx,key.color,.44);
                // An asymmetrical, broad cut-paper light band. Gate off eyes and paws.
                float shine=1-abs(dot(comb,h)-.19);
                float sheen=smoothstep(.54+.20*p,.77+.10*p,shine+ink*.36)
                            *smoothstep(.45,.96,dot(n,h))*(.2+.8*day);
                float crest=smoothstep(.72,.94,shine+ink*.22)*smoothstep(.7,.97,dot(n,h));
                float back=1-smoothstep(.3,.68,i.state.z);
                float3 locks=rgb*float3(1.16,1.11,1.05)+float3(.072,.036,.017);
                rgb+=cover*ink*locks;
                rgb+=cover*_Sheen*float3(1,.85,.73)*((.016+.05*p)*sheen+.041*p*crest)*(.53+.47*back);
                // The shoulder-to-tail glint has a finite lifetime and follows the coat UVs.
                float along=(i.uv.z-lerp(-.16,1.16,_Drift.w))/.235;
                float arc=i.state.z-.265-.055*along+.05*along*along-.20*ink;
                float tip=saturate(1-along*along);
                float band=1-smoothstep(.040*tip,.040*tip+.038,abs(arc));
                float accent=1-smoothstep(.010*tip,.010*tip+.011,abs(arc-.087-.032*along));
                float pulse=smoothstep(0,.74,tip)*(band+.65*accent);
                rgb+=cover*_Sheen*float3(.145,.111,.078)*pulse*(.25+.75*sheen)*day;
                float rim=1-saturate(dot(n,v));
                rgb+=cover*_Sheen*(.027+.041*p)*smoothstep(.52,.88,rim)*float3(.86,.95,1);
                return half4(MixFog(max(rgb,0),i.state.w),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
