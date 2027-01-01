Shader "Beaver Animated/Portrait"
{
    Properties
    {
        _Amber("Fur",Color)=(.709,.439,.237,1)
        _Biscuit("Cheeks",Color)=(.93,.695,.415,1)
        _Milk("Muzzle",Color)=(.995,.885,.701,1)
        _Blink("Blink",Range(0,1))=0
    }
    SubShader
    {
        Tags{ "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags{"LightMode"="UniversalForwardOnly"}
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Amber,_Biscuit,_Milk;
            float _Blink;
            CBUFFER_END
            struct V {
                float4 pos:SV_POSITION;
                float3 world:TEXCOORD0;
                float3 normal:TEXCOORD1;
                float3 p:TEXCOORD2;
                float4 id:TEXCOORD3;
                float4 shadow:TEXCOORD4;
                float fog:TEXCOORD5;
            };
            V vert(float3 p:POSITION,float3 n:NORMAL,float2 id:TEXCOORD0,float2 uv:TEXCOORD1)
            {
                V o;
                if(id.x==2||id.x==3){
                    float t=(abs(p.x)-.42)*8;
                    p.y=lerp(p.y,.227-.034*t*t,_Blink*.926);
                    p.z-=.042*_Blink;
                }
                VertexPositionInputs vp=GetVertexPositionInputs(p);
                o.pos=vp.positionCS;
                o.world=vp.positionWS;
                o.normal=TransformObjectToWorldNormal(n);
                o.p=p;
                o.id=float4(id,uv);
                o.shadow=GetShadowCoord(vp);
                o.fog=ComputeFogFactor(vp.positionCS.z);
                return o;
            }
            float hash(float2 x){
                float3 q=frac(x.xyx*float3(.1031,.103,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float noise(float2 p){
                float2 i=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),
                        lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
            }
            float blob(float2 p){return exp(-dot(p,p));}
            float lock(float2 uv){
                float px=fwidth(uv.y);
                uv.x+=hash(floor(uv.y).xx);
                float k=hash(floor(uv));
                float2 a=frac(uv)-.5;
                float edge=saturate(.96-4*a.x*a.x);
                float width=abs(a.y-.18*edge+(k-.5)*a.x*.65);
                return (k-.42)*edge*(1-smoothstep(.028,.045+.36*edge+px*.16,width))
                    *(1-smoothstep(.46,1.6,px));
            }
            half4 frag(V i):SV_Target
            {
                float id=round(i.id.x);
                float3 p=i.p, n=SafeNormalize(i.normal);
                float x=abs(p.x),y=p.y,z=p.z;
                float3 v=GetWorldSpaceNormalizeViewDir(i.world);
                Light key=GetMainLight(i.shadow);
                float d=saturate(.48+.52*dot(key.direction,n));
                float rim=1-saturate(dot(n,v));
                float3 h=SafeNormalize(v+key.direction);
                float spec=saturate(dot(n,h));
                float2 xy=float2(x,y);
                float face=smoothstep(0,.5,z);
                float3 col=float3(.04,.012,.006);
                float3 shine=0;
                float top=saturate(.5+.56*n.y);
                float fur=0;
                float pigment=0;
                if(id==0||id==11){
                    float angle=atan2(x+.001,y+.094);
                    float2 comb=float2(length(float2(x,y+.09))*.76-.86*z,angle*.46-.07*z);
                    comb.y+=.031*noise(comb*float2(5,9))+.007*noise(comb*float2(14,24));
                    float brush=lock(comb*float2(5.3,29));
                    float fine=lock(comb*float2(10,103));
                    pigment=.54*brush+.51*fine+.19*(noise(comb*float2(6,57))-.5);
                    float patch=blob((xy-float2(.588,-.109))/float2(.363,.294))*smoothstep(-.46,.42,z);
                    float socket=blob((xy-float2(.42,.244))/float2(.184,.163))*face;
                    float arch=blob((xy-float2(.43,.396))/float2(.18,.082))*face;
                    float cheek=length(float2((x-.168)/.271,(y+.117)/.243));
                    float bridge=length(float2(x/.284,(y+.02)/.242));
                    float trim=1-smoothstep(.778,1.07,min(cheek,bridge)+.13*pigment);
                    float chin=blob(float2(x/.398,(y+.57)/.172))*face;
                    float throat=1-smoothstep(-.82,-.61,y);
                    float dark=blob(float2(x/.36,(y+.38)/.155))*face;
                    col=lerp(_Amber.rgb,_Biscuit.rgb,.84*patch+.39*arch+.6*chin);
                    col*=1-.67*socket-.28*throat;
                    col=lerp(col,_Milk.rgb,trim*face);
                    col*=1-.66*dark;
                    col*=1+pigment*(1-.58*trim*face);
                    col+=float3(.079,.042,.018)*max(0,pigment);
                    fur=1;
                }
                if(id==1){
                    float t=i.id.w;
                    col=lerp(float3(.046,.014,.009),float3(.173,.06,.033),smoothstep(.09,.36,t));
                    col=lerp(col,_Amber.rgb,smoothstep(.32,.435,t));
                    col=lerp(col,_Biscuit.rgb,.8*blob(float2((t-.47)/.073,0)));
                    fur=.7;
                }
                if(id==2){
                    float edge=smoothstep(.46,.88,rim);
                    col=lerp(float3(.007,.0027,.002),float3(.107,.041,.013),saturate(.42-2*n.y)*(.23+edge*.77));
                    shine=float3(.026,.034,.04)*smoothstep(.1,.78,n.y);
                    float3 catchDir=SafeNormalize(v+.4*float3(-.77,1,.12));
                    float spot=dot(n,catchDir);
                    shine+=float3(1.55,1.42,1.23)*smoothstep(.975,.996,spot);
                    shine+=float3(.49,.38,.31)*smoothstep(.992,.999,dot(n,SafeNormalize(v+float3(.29,-.22,0))));
                    shine*=1-_Blink;
                }
                if(id==3)col=float3(.061,.023,.011)*(.68+.61*n.y);
                if(id==4){
                    col=float3(.054,.029,.021)*(.72+.58*top);
                    shine=float3(.117,.105,.098)*smoothstep(.14,.83,n.y)+.28*pow(spec,48);
                }
                if(id==5)col=float3(.027,.009,.006);
                if(id==6)col=lerp(float3(.164,.052,.03),float3(.045,.012,.009),smoothstep(.06,.41,i.id.w));
                if(id==7){
                    float edge=1-smoothstep(.006,.021,x);
                    col=lerp(float3(1,.888,.695),float3(.144,.059,.029),.92*edge);
                    col*=.73+.27*smoothstep(-.5,-.38,y);
                }
                if(id==8)col=float3(.781,.539,.32);
                if(id==9)col=float3(.295,.114,.047);
                if(id==10)col=float3(.285,.143,.062);
                float day=lerp(d,smoothstep(.38,.79,d+pigment*.19),.28)*key.shadowAttenuation;
                float3 light=lerp(float3(.45,.361,.341),float3(1.12,1.04,.956),day);
                light*=lerp(1,key.color,.12);
                if(id==7||id==8)light=lerp(light,1,.64);
                float3 rgb=col*light+shine;
                rgb+=fur*float3(1,.68,.36)*(.038*pow(spec,13)+.25*pow(rim,2.67)*(.18+.82*top));
                rgb*=1-.38*pow(rim,5)*fur;
                return half4(MixFog(max(0,rgb),i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
