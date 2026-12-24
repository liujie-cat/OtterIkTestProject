// Crest Ocean System

// This file is subject to the MIT License as seen in the root of this folder structure (LICENSE)

// River adaptation: one vector batch, local bathymetry, analytic slopes, no ocean LOD arrays.
float4 _WaveK, _WaveX, _WaveZ, _Amplitude, _Omega;
float3 ComputeGerstner(float2 worldPosXZ, float depth, float t, out float2 slope)
{
    float4 wt=saturate(depth*_WaveK/PI);
    float4 angle=_WaveK*(_WaveX*worldPosXZ.x+_WaveZ*worldPosXZ.y)-_Omega*t+float4(.2,1.7,4,5);
    float4 sn,cs;
    sincos(angle,sn,cs);
    float4 disp=-_Amplitude*sn*wt;
    slope=float2(dot(disp*_WaveK,_WaveX),dot(disp*_WaveK,_WaveZ));
    return float3(dot(disp,_WaveX),dot(_Amplitude*cs,wt),dot(disp,_WaveZ));
}
