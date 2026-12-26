// Crest LODs follow the otter. The outer portion of each cascade cross-fades
// into the next coarser simulation, independently of screen resolution.
Texture2DArray<float4> _BrookWaves;
SamplerState sampler_BrookWaves;
Texture2DArray<float> _BrookFoam;
SamplerState sampler_BrookFoam;
float4 _BrookLod[4];
float _CrestOn;


float3 RiverUV(float2 world,int slice){
    float4 tile=_BrookLod[slice];
    return float3((world-tile.xy)*tile.z+.5,slice);
}
float3 RiverField(float2 p,out float foam){
    float2 world=p;
    float2 d=abs(world-_BrookLod[0].xy);
    float cascade=clamp(log2(max(.01,max(d.x,d.y)*_BrookLod[0].z)*3.08),0,3);
    int level=min(2,(int)cascade);
    float fade=smoothstep(.42,.98,frac(cascade));
    if(cascade>=3)fade=1;
    float3 uv=RiverUV(world,level),next=RiverUV(world,level+1);
    float4 h=lerp(_BrookWaves.SampleLevel(sampler_BrookWaves,uv,0),
                  _BrookWaves.SampleLevel(sampler_BrookWaves,next,0),fade);
    foam=lerp(_BrookFoam.SampleLevel(sampler_BrookFoam,uv,0),
              _BrookFoam.SampleLevel(sampler_BrookFoam,next,0),fade);
    return float3(h.x,h.y+h.w,h.z);
}
