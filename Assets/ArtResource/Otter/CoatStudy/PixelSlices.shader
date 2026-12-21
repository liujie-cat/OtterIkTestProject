Shader "Hidden/Otter/Pixel Slices"
{
    Properties { _MainTex("Height layers",2D)="black"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float4 _SliceOrigin, _SliceTile, _SliceLayout;
            struct Interpolants { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };

            Interpolants vert(uint id:SV_VertexID)
            {
                uint corner = id % 6, layer = id / 6;
                float2 uv = float2(corner == 2 || corner == 4 || corner == 5, corner == 1 || corner == 2 || corner == 4);
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 forward = normalize(cross(right,float3(0,1,0)));
                float3 p = _SliceOrigin.xyz + float3(0,layer*_SliceOrigin.w,0)
                    + (uv.x-.5)*_SliceTile.x*right + (uv.y-.5)*_SliceTile.y*forward;
                // Lift pigment just enough to clear the skinned coat in hybrid mode.
                p += GetWorldSpaceNormalizeViewDir(p)*(_SliceTile.w*1.3*_SliceOrigin.w);
                Interpolants o;
                o.pos = TransformWorldToHClip(p);
                uint columns = (uint)_SliceLayout.x;
                o.uv = (float2(layer%columns, layer/columns) + uv) / _SliceLayout.xy;
                return o;
            }

            half4 frag(Interpolants i):SV_Target
            {
                half4 ink = SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
                clip(ink.a-.1);
                float l=dot(ink.rgb,float3(.24,.64,.12));
                float3 colour;
                if (_SliceTile.w>.5)
                {
                    // Leave the face, pale bib, webbing and paws on the original skin.
                    clip(min(ink.a-.7,min(l-.038,.415-l)));
                    colour = l<.099?float3(.093,.040,.039):l<.164?float3(.215,.082,.046):
                             l<.216?float3(.425,.187,.079):float3(.604,.335,.149);
                    return half4(lerp(ink.rgb,colour,.66),1);
                }
                colour = l<.029?float3(.014,.008,.011):l<.068?float3(.046,.021,.017):
                         l<.127?float3(.139,.064,.027):l<.20?float3(.295,.135,.057):
                         l<.32?float3(.44,.21,.089):l<.50?float3(.615,.41,.232):
                         l<.72?float3(.865,.682,.418):float3(1,.92,.697);
                return half4(lerp(ink.rgb,colour,.78),1);
            }
            ENDHLSL
        }
    }
}
