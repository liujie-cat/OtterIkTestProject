// An orthographic tile with height as its clip depth. The hardware clips
// triangles against both faces of the slab before running the coat shader.
float4 _OtterPlane, _OtterGrid;
float4 OtterSlicePosition(float3 world)
{
    float3 r = world - _OtterPlane.xyz;
    float2 xy = mul((float3x3)UNITY_MATRIX_V, r).xy * _OtterGrid.xy;
#if UNITY_UV_STARTS_AT_TOP
    xy.y = -xy.y;
#endif
    float z = .5 + r.y * _OtterPlane.w;
#if !UNITY_REVERSED_Z
    z = lerp(UNITY_NEAR_CLIP_VALUE, 1, 1-z);
#endif
    return float4(xy, z, 1);
}
