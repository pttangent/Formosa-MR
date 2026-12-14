#ifndef FORMOSA_INCLUDED
#define FORMOSA_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
CBUFFER_START(UnityPerMaterial)
    half4 _BaseColor;
    float _Ring;
CBUFFER_END

struct Attributes
{
    float4 positionOS : POSITION;
    float3 normalOS : NORMAL;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};
struct Varyings
{
    float4 positionCS : SV_POSITION;
    half3 normalWS : TEXCOORD0;
    float3 viewWS : TEXCOORD1;
    float3 local : TEXCOORD2;
    UNITY_VERTEX_OUTPUT_STEREO
};
Varyings Vert(Attributes v)
{
    Varyings o;
    UNITY_SETUP_INSTANCE_ID(v);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float3 world = TransformObjectToWorld(v.positionOS.xyz);
    o.positionCS = TransformWorldToHClip(world);
    o.normalWS = TransformObjectToWorldNormal(v.normalOS);
    o.viewWS = GetWorldSpaceViewDir(world);
    o.local = v.positionOS.xyz;
    return o;
}
static const half3 Ink = half3(.037, .027, .024);
static const half3 Cream = half3(1, .94, .87);
#endif
