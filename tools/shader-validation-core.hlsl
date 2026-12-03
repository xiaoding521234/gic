#ifndef GIC_SHADER_VALIDATION_CORE
#define GIC_SHADER_VALIDATION_CORE

// Compile-only stand-ins for the URP helpers used by the terrain shaders.
#define TEXTURE2D(name) Texture2D<float4> name
#define SAMPLER(name) SamplerState name
#define CBUFFER_START(name) cbuffer name {
#define CBUFFER_END };
#define SAMPLE_TEXTURE2D(tex, samplerName, uv) tex.Sample(samplerName, uv)

cbuffer GicValidationGlobals
{
    float4x4 _ValidationObjectToWorld;
    float4x4 _ValidationObjectToClip;
    float4 _ValidationCamera;
    float4 _Time;
};

float3 TransformObjectToWorld(float3 p) { return mul(_ValidationObjectToWorld, float4(p, 1)).xyz; }
float3 TransformObjectToWorldNormal(float3 n) { return normalize(mul((float3x3)_ValidationObjectToWorld, n)); }
float3 GetWorldSpaceViewDir(float3 p) { return _ValidationCamera.xyz - p; }
float4 TransformObjectToHClip(float3 p) { return mul(_ValidationObjectToClip, float4(p, 1)); }

#endif
