Shader "Beaver Animated/Willow Coat"
{
    Properties
    {
        [MainTexture] _BaseMap("Original colour",2D)="white"{}
        [Normal] _BumpMap("Original normals",2D)="bump"{}
        [NoScaleOffset] _Groom("Rest coordinates and regions",2D)="black"{}
        [NoScaleOffset] _FurBasis("Paper Coat locks",2D)="gray"{}
        _Honey("Coat",Color)=(.70,.443,.249,1)
        _Cream("Muzzle and belly",Color)=(.978,.821,.578,1)
        _Locks("Clumps",Range(0,2))=1
        _Nap("Fine fibres",Range(0,2))=1
        _Sheen("Soft edge",Range(0,2))=1
        _Portrait("Portrait palette",Range(0,1))=0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../ArtResource/Otter/CoatStudy/CoatFit.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_FurBasis); SAMPLER(sampler_FurBasis);
            TEXTURE2D(_Groom);
            CBUFFER_START(UnityPerMaterial)
                float4 _Honey, _Cream;
                float _Locks,_Nap,_Sheen,_Portrait;
            CBUFFER_END
            struct V {
                float4 pos:SV_POSITION;
                float3 world:TEXCOORD0;
                float3 normal:TEXCOORD1;
                float4 tangent:TEXCOORD2;
                float2 uv:TEXCOORD3;
                float4 rest:TEXCOORD4;
                float4 shadow:TEXCOORD5;
                float fog:TEXCOORD6;
            };
            V vert(float3 p:POSITION,float3 n:NORMAL,float4 t:TANGENT,float2 uv:TEXCOORD0,uint id:SV_VertexID)
            {
                V o;
                VertexPositionInputs vp=GetVertexPositionInputs(p);
                o.pos=vp.positionCS;
                o.world=vp.positionWS;
                o.normal=TransformObjectToWorldNormal(n);
                o.tangent=float4(TransformObjectToWorldDir(t.xyz),t.w*GetOddNegativeScale());
                o.uv=uv;
                o.shadow=GetShadowCoord(vp);
                o.fog=ComputeFogFactor(vp.positionCS.z);
                // A separate lookup keeps the imported skin, UVs and all animation data intact.
                o.rest=LOAD_TEXTURE2D(_Groom,uint2(id%128,id/128));
                return o;
            }
            float hash(float2 x)
            {
                float3 a=frac(x.xyx*float3(.1031,.103,.0973));
                a+=dot(a,a.yzx+33.33);
                return frac((a.x+a.y)*a.z);
            }
            float noise(float2 p)
            {
                float2 i=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),
                    lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
            }
            float spot(float2 p) { return exp(-dot(p,p)); }
            // Tapered strokes in comb space. Fade out subpixel fibres in the pixel view.
            float fibre(float2 comb)
            {
                float2 uv=comb*float2(37,320);
                float size=fwidth(uv.y);
                uv.x+=hash(floor(uv.y).xx);
                float2 cell=floor(uv);
                float q=hash(cell);
                float2 local=frac(uv)-.5;
                float lengthMask=saturate(.96-4*local.x*local.x);
                float strand=abs(local.y+(q-.5)*local.x*.61-.07*lengthMask);
                return lengthMask*(1-smoothstep(.015,.095+.09*lengthMask+size*.25,strand))
                    *(1-smoothstep(.32,1.08,size))*(q-.44);
            }
            float tuft(float2 chart)
            {
                float4 b=SAMPLE_TEXTURE2D(_FurBasis,sampler_FurBasis,saturate(chart)).rgba;
                return (b.r-128.0/255.0)/1.45+dot((b.gba*255-128)/127,CoatWeights(.04,0,.9));
            }
            half4 frag(V i):SV_Target
            {
                float3 n=normalize(i.normal), v=GetWorldSpaceNormalizeViewDir(i.world);
                float3 t=SafeNormalize(i.tangent.xyz);
                float3 b=cross(n,t)*i.tangent.w;
                float3 nm=UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.uv));
                float3 paint=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                float3 blurred=SAMPLE_TEXTURE2D_BIAS(_BaseMap,sampler_BaseMap,i.uv,3).rgb;
                float pigment=LinearToSRGB(dot(paint,float3(.3,.59,.11)));
                float detail=pigment-LinearToSRGB(dot(blurred,float3(.3,.59,.11)));
                float3 p=i.rest.xyz;
                float x=abs(p.x), y=p.y, z=p.z;
                float part=round(i.rest.w);
                float head=part==1, body=part==2, leg=part==3;
                float ears=part==4, eye=part==5, tail=part==6, foot=part==7;
                float nose=head*smoothstep(.469,.477,z)*(1-smoothstep(.86,1.04,length(float2(x/.021,(y-.250)/.018))));
                float lip=head*(1-smoothstep(.115,.23,pigment))*smoothstep(.40,.453,z)*(1-smoothstep(.205,.216,y));
                float fur=saturate(head+body+leg+ears*.60-nose-lip);
                // A short radial comb on the snout blends into longer, swept flank fibres.
                float radius=length(float2(x,(y-.24)*.91));
                float angle=atan2(x+.00001,y-.24);
                float h=atan2(x+.00001,y-(.25-.085*smoothstep(.27,.54,-z)))/PI;
                float2 axial=float2(-z+.10*abs(y-.26),h*.46);
                float2 face=float2(radius-.76*z,angle*.068+.045*z);
                float2 limbs=float2(-y+.25*z,.81*z+.49*x+.27*y);
                float2 chart=lerp(lerp(axial,limbs,leg),face,head+ears);
                float2 f=chart*float2(43,540);
                float drift=noise(chart*float2(23,44))*4.5+noise(chart*float2(48,95))*.82;
                f.y+=drift+.26*sin(1.5*f.x+f.y*.21);
                float fade=1-smoothstep(.48,1.85,fwidth(f.y));
                float thread=(noise(f)-.5)*.33*fade+(noise(f*float2(.66,.45))-.5)*.20;
                float strand=fibre(chart+float2(0,drift*.0011))*lerp(.46,1,head);
                float broad=noise(f*float2(.26,.135))-.5;
                float2 locks=float2((.26-z)*1.12+COAT_NAPE_U,h);
                locks=lerp(locks,float2(.24+(.48-z)*2.1,angle/PI),head);
                locks=lerp(locks,float2(.93-2.20*y,.42+1.45*z+.38*x),leg);
                float ink=tuft(locks)*_Locks;
                float textureValue=((thread+.17*broad)*(1-.42*leg)+detail*1.57+.78*strand)*_Nap+.46*ink;
                float cream=body*smoothstep(.57,.91,h+.09*textureValue)*smoothstep(-.46,-.04,z);
                cream*=1-.64*smoothstep(.16,.27,z);
                float muzzle=length(float2(x/.059,(y-.226)/.054));
                float bib=head*(1-smoothstep(.71,1.19,muzzle))*smoothstep(.404,.473,z);
                float chin=head*(1-smoothstep(.147,.214,y));
                cream=saturate(max(.78*cream,max(bib*.93,chin*.49))+.12*textureValue);
                float brow=head*spot(float2((x-.047)/.024,(y-.312)/.009))*smoothstep(.34,.39,z);
                float socket=head*spot(float2((x-.049)/.019,(y-.289)/.014))*smoothstep(.355,.39,z);
                float cheek=head*spot(float2((x-.064)/.031,(y-.222)/.045))*smoothstep(.30,.43,z);
                float3 base=_Honey.rgb*lerp(.55,1,smoothstep(.05,.4,y));
                base=lerp(base,_Cream.rgb,.32*brow+.25*cheek);
                base=lerp(base,_Cream.rgb,cream);
                float tone=clamp(.23+1.88*pigment,.35,1.29);
                base*=lerp(tone,1,.48*cream)*(1-.67*socket);
                base*=1+textureValue*lerp(1.12,.87,cream);
                base*=1-.36*body*smoothstep(.12,.26,z)*(1-smoothstep(.2,.34,y));
                base*=1-.26*leg*(1-smoothstep(.07,.127,x));
                base*=1-.27*head*(1-smoothstep(.255,.32,z));
                base+=max(0,textureValue)*float3(.115,.055,.022);
                float cuff=leg*(1-smoothstep(.056,.15,y+.018*textureValue));
                cuff=lerp(cuff,leg*(1-smoothstep(.049,.095,y+.020*textureValue)),_Portrait);
                // Carry the wrist fur onto the palm and taper it over the instep.
                float front=step(0,z);
                float root=lerp(-.287,.180,front);
                float tip=lerp(-.169,.242,front);
                float sock=(1-smoothstep(root,tip,z+.018*textureValue))*
                    smoothstep(.004,.041,y+.003*textureValue)*saturate(foot+cuff);
                float3 paw=float3(.114,.055,.034)*(.58+1.39*pigment);
                float3 down=_Honey.rgb*(.40+.69*textureValue)*lerp(.77,1.07,front);
                base=lerp(base,lerp(paw,down,sock),foot+cuff);
                fur=saturate(fur+sock);
                base=lerp(base,float3(.111,.066,.049)*(.15+pigment*3.3),tail);
                float2 scales=float2(z+x,z-x)*32;
                float2 cell=abs(frac(scales)-.5);
                float groove=1-smoothstep(.018,.073+fwidth(scales.x)*.5,min(cell.x,cell.y));
                base*=1+_Portrait*(.14*foot+tail*(.39-.64*groove));
                base=lerp(base,paint*1.48+float3(.032,.010,.006),ears*.84);
                base=lerp(base,float3(.032,.018,.013)*(.09+4*pigment),max(nose,lip));
                base=lerp(base,float3(.006,.003,.002)+paint*.18,eye);
                if(part==8) base=paint*.63;
                float wet=saturate(nose+eye);
                n=SafeNormalize(n+(t*nm.x+b*nm.y)*(.35+.25*tail-.24*foot-.25*wet));
                Light key=GetMainLight(i.shadow);
                float nl=dot(n,key.direction);
                float diffuse=saturate(.36+.64*nl);
                float cut=smoothstep(.02,.62,nl+.38*textureValue);
                float day=lerp(diffuse,cut,.36*fur)*key.shadowAttenuation;
                float3 light=lerp(float3(.31,.255,.266),float3(1.10,1.014,.935),day);
                light*=lerp(1,key.color,.16);
                float rim=1-saturate(dot(n,v));
                float3 sun=SafeNormalize(v+key.direction);
                float spec=saturate(dot(n,sun));
                float3 rgb=base*light;
                float glow=(.42+.58*saturate(n.y))*(.78+textureValue);
                rgb+=_Sheen*fur*float3(1,.68,.34)*glow*(.24*pow(rim,2.6)+.043*pow(spec,10));
                rgb+=(foot+tail)*float3(.07,.051,.04)*pow(spec,14);
                rgb+=wet*float3(1,.94,.85)*(.26*pow(spec,98)+.061*pow(spec,14)+.025*rim);
                rgb+=eye*float3(.38,.31,.20)*spot(float2((x-.051)/.0025,(y-.293)/.0021));
                rgb+=eye*float3(1,.96,.85)*smoothstep(.955,.997,spec);
                return half4(MixFog(max(rgb,0),i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
