Shader "Formosa/Companion Toon"
{
    Properties { [MainColor] _BaseColor ("Colour", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Formosa.hlsl"
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n = normalize(i.normalWS);
                half3 v = normalize(i.viewWS);
                // Fixed studio light keeps the same colour cues in unlit passthrough.
                half light = dot(n, half3(-.48,.8,-.36));
                half3 shade = lerp(half3(.48,.36,.34), half3(.82,.72,.66), smoothstep(.02,.09,light));
                shade = lerp(shade, 1, smoothstep(.52,.59,light));
                half3 rgb = _BaseColor.rgb * shade;
                half gloss = dot(n, normalize(v + half3(-.48,.8,-.36)));
                rgb = lerp(rgb, Cream, .32 * smoothstep(.972,.995,gloss));
                half facing = saturate(dot(n,v));
                // Inner cream keyline and ink silhouette in one depth-writing pass.
                rgb = lerp(rgb, Cream, .78 * (1-smoothstep(.38,.45,facing)));
                rgb = lerp(Ink, rgb, smoothstep(.24,.30,facing));
                return half4(rgb,1);
            }
            ENDHLSL
        }
        // Expand back faces in world units. The solid pass keeps its depth and
        // occludes the centre, leaving only a narrow high-contrast silhouette.
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Front
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Outline
            #pragma fragment Stroke
            #pragma multi_compile_instancing
            #include "Formosa.hlsl"
            Varyings Outline(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o = Vert(v);
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(p + o.normalWS*.0011);
                return o;
            }
            half4 Stroke(Varyings i):SV_Target { return half4(Ink,1); }
            ENDHLSL
        }
    }
}
