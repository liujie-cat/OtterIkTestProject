Shader "Otter/Crest River"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #include "Engine/Basin.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Crest/GerstnerShared.hlsl"

            float4 _Impulses[32], _Flow[32];
            float _Clock;
            float2 _StreamOffset;
            float4 _Swimmer;
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float2 slope : TEXCOORD1;
                float2 white : TEXCOORD2;
            };

            Varyings Vert(float3 vertex : POSITION)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(vertex);
                float2 slope;
                float foam = 0, crest = 0;
                float3 wave;
                if (_CrestOn > .5)
                {
                    float ignored;
                    wave = RiverField(p.xz,foam);
                    float2 dy = float2(RiverField(p.xz+float2(.025,0),ignored).y,
                        RiverField(p.xz+float2(0,.025),ignored).y) - wave.y;
                    slope = dy * 17.2;
                }
                else
                {
                    wave = ComputeGerstner(p.xz, 1, _Clock, slope);
                    slope *= .43;
                }
                // Travelling pressure ridge with a trailing trough. Bias the bow and
                // paddle arcs along their original stroke direction, even while turning.
                [loop] for (int j = 0; j < (_CrestOn > .5 ? 0 : 32); ++j)
                {
                    float4 source = _Impulses[j];
                    float age = _Clock - source.z;
                    if (source.w <= 0 || age > 1.16) continue;
                    float4 f = _Flow[j];
                    float2 d = p.xz - source.xy;
                    float radius = f.z + age * .32;
                    if (dot(d,d) > (radius + .12) * (radius + .12)) continue;
                    float dist = max(.001, length(d));
                    float facing = saturate(1 - length(f.xy) + dot(f.xy, d / dist));
                    float power = source.w * saturate(1 - age / 1.16) * (.16 + .84 * facing);
                    float q = (dist - radius) * 42;
                    float rim = exp2(-q*q);
                    float trough = exp2(-(q+1.55)*(q+1.55));
                    wave.y += power * .008 * (rim - .66 * trough);
                    slope -= power * d / dist * .19 * (q * rim - .66 * (q+1.55) * trough);
                    crest = max(crest, power * rim);
                    foam = max(foam, power * f.w * rim * saturate(1 - age * 1.85));
                }
                p.y += wave.y;
                o.pos = TransformWorldToHClip(p);
                o.world = p;
                o.slope = slope;
                o.white = float2(crest,foam);
                return o;
            }

            float Hash(float2 p)
            {
                float3 h = frac(p.xyx * float3(.1031,.1030,.0973));
                h += dot(h,h.yzx + 33.33);
                return frac((h.x+h.y)*h.z);
            }
            float Noise(float2 p)
            {
                float2 i = floor(p), u = frac(p);
                u = u*u*(3-2*u);
                return lerp(lerp(Hash(i),Hash(i+float2(1,0)),u.x),
                            lerp(Hash(i+float2(0,1)),Hash(i+1),u.x),u.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.world.xz;
                float2 uv = GetNormalizedScreenSpaceUV(i.pos);
                float bed = LinearDepthToEyeDepth(SampleSceneDepth(uv));
                float depth = max(0, (bed + TransformWorldToView(i.world).z) * UNITY_MATRIX_V[2].y);
                float2 stream = p - _StreamOffset;
                float2 reflected = stream + .19 * i.slope;
                float pools = Noise(reflected * 1.3) + .32 * Noise(reflected * 4.6);
                float chop = Noise(reflected * float2(29,7) + .24 * _Clock);
                float fleck = Noise(stream * float2(65,42) - .38 * _Clock);
                float shore = smoothstep(1.1,2.36,abs(p.x)+.46*(pools-.5));
                float3 color = lerp(float3(.006,.13,.215),float3(.026,.45,.50),saturate(pools*.78));
                color = lerp(color,float3(.14,.63,.47),shore);
                color *= 1 - .32 * smoothstep(1.55,2.3,abs(p.x)+.21*chop);
                color += .006 * floor(3 * chop + 10*i.slope.y);
                float shine = .61 * smoothstep(.084,.16,dot(i.slope,float2(.71,.71))) * smoothstep(.56,.82,chop);
                shine += .26 * smoothstep(.85,.91,chop) + .05 * smoothstep(.78,.80,pools);
                // Keep the face readable through reflected glints on a deep dive.
                float2 delta = TransformWorldToView(i.world).xy - TransformWorldToView(_Swimmer.xyz).xy;
                float clear = _Swimmer.w;
                shine *= smoothstep(.95,1.18,depth) * (1-clear);
                // Keep the travelling ripple after the broken surface foam dissolves.
                float glints = smoothstep(.38,.79,fleck);
                float contact = (1-smoothstep(.003,.017,depth)) * (.14 + .46*glints);
                color += i.white.x * float3(.014,.065,.064) * (.55 + .45*fleck);
                float white = max(contact, i.white.x * .13 + i.white.y * (.14 + .61*glints));
                white = saturate(white + shine);
                color = lerp(color,float3(.84,1,.94),white);
                float opacity = .29+.41*smoothstep(.94,1.23,depth);
                return half4(color,lerp(lerp(opacity,.97,white),.06,clear));
            }
            ENDHLSL
        }
    }
}
