Shader "Otter/Study/Paper Tufts"
{
    Properties
    {
        _Flow("Pressure and loft",Vector)=(0.05,0.05,0.05,1)
        [HideInInspector] _Tufts("Card visibility",Float)=1
        [HideInInspector] _FurContact("Ball centre and radius",Vector)=(0,0,0,0)
    }
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest"}
        Pass
        {
            Tags {"LightMode"="UniversalForwardOnly"}
            Cull Off
            ZWrite On
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "OtterSlicePass.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Flow;
                float4 _FurContact;
                float _Tufts;
            CBUFFER_END
            struct Card { float4 vertex:POSITION; float3 n:NORMAL; float2 uv:TEXCOORD0; float2 region:TEXCOORD1; float2 tuft:TEXCOORD2; };
            struct Interpolants {
                float4 pos:SV_POSITION;
                float3 uv:TEXCOORD0;
                float3 n:TEXCOORD1;
                float4 shadow:TEXCOORD2;
                float3 world:TEXCOORD3;
                float3 cardData:TEXCOORD4;
            };
            Interpolants vert(Card a)
            {
                Interpolants o;
                float loft=saturate(.65+.35*_Flow.w);
                float at=saturate((a.region.x-.09)*1.28);
                float press=saturate(dot(_Flow.xyz,float3((1-at)*(1-at),2*at*(1-at),at*at)));
                VertexPositionInputs vp=GetVertexPositionInputs(a.vertex.xyz);
                // Let the tips settle against the skin before the ball reaches them.
                float radius=_FurContact.w;
                if (radius>0)
                    press=max(press,1-smoothstep(radius,1.32*radius,distance(vp.positionWS,_FurContact.xyz)));
                float settle=1-loft*(1-press);
                o.cardData=float3(a.region.y,a.tuft.x,press);
                o.n=TransformObjectToWorldNormal(a.n);
                vp.positionWS-=o.n*(.83*a.tuft.y*settle*a.uv.x*a.uv.x);
                vp.positionCS=TransformWorldToHClip(vp.positionWS);
                o.pos=_OtterPlane.w>0 ? OtterSlicePosition(vp.positionWS) : vp.positionCS;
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
                float shade=i.cardData.x, phase=i.cardData.y, press=i.cardData.z;
                v+=.062*(phase-.5)+.05*(1-u)*u;
                float a=tip(v,.22,.78+.11*phase,.24);
                float b=tip(v,.53,.99-.04*phase,.31);
                float c=tip(v,.81,.84-.13*phase,.23);
                float edge=max(a,max(b,c));
                // Round off the exposed corner of the far blade.
                edge=min(edge,.96-2.0*abs(v-.5)*abs(v-.5));
                clip(min(_Tufts-.5,edge-u-.07*press));
                Light key=GetMainLight(i.shadow);
                float3 n=normalize(i.n);
                float nl=dot(n,key.direction);
                float day=lerp(smoothstep(-.12,.07,nl),saturate(.5+.5*nl),.38)*key.shadowAttenuation;
                float3 light=lerp(float3(.54,.56,.63),float3(1,.94,.86),day);
                light+=smoothstep(.56,.85,nl)*float3(.15,.145,.13);
                light*=.88+.12*smoothstep(.09,.61,dot(n,GetWorldSpaceNormalizeViewDir(i.world)));
                float facing=abs(dot(n,GetWorldSpaceNormalizeViewDir(i.world)));
                float3 cream=lerp(float3(.770,.667,.542),float3(.747,.654,.535),smoothstep(.40,.94,u));
                float3 cocoa=lerp(float3(.235,.12,.077),float3(.202,.103,.066),shade-1);
                // Carry the same warm light cut and lifted edge as the flank.
                float3 paper=lerp(float3(.49,.49,.57),float3(.94,.885,.84),smoothstep(.22,.31,nl)*key.shadowAttenuation);
                paper+=float3(.20,.18,.139)*smoothstep(.70,.79,nl)*key.shadowAttenuation;
                paper*=.88+.12*smoothstep(.09,.61,dot(n,GetWorldSpaceNormalizeViewDir(i.world)));
                light=lerp(light,paper,shade<.5 ? .19 : .60);
                float3 colour=shade<.5 ? cream : cocoa*(.89+.15*u);
                float wing=lerp(.95,1.04,smoothstep(-.015,.025,b-max(a,c)));
                colour*=wing*(.965+.055*phase);
                // At grazing angles the card supplies the actual contour.
                // Face-on, let the underlying painted roots show through.
                float tipWeight=smoothstep(.32,.93,u);
                float alpha=lerp(.94,shade<.5 ? .12+.80*tipWeight : .06+.48*tipWeight,
                                 smoothstep(.09,.35,facing));
                alpha*=smoothstep(0,.063,edge-u-.07*press);
                // A card may cross the sphere between vertices. Hide just that
                // contact patch so the ball reads cleanly without drawing over paws.
                if (_FurContact.w>0)
                    alpha*=smoothstep(1.01*_FurContact.w,1.14*_FurContact.w,distance(i.world,_FurContact.xyz));
                clip(alpha-.044);
                return half4(MixFog(colour*light*lerp(1.0.xxx,key.color,.44),i.uv.z),_OtterPlane.w>0 ? 1 : alpha);
            }
            ENDHLSL
        }
    }
}
