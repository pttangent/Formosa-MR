Shader "Formosa/Companion Enamel"
{
    Properties
    {
        [MainColor] _BaseColor ("Face", Color) = (1,1,1,1)
        _Side ("Lip", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _Side;
            CBUFFER_END
            struct Input { float3 p:POSITION; half3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 p:SV_POSITION; half3 n:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Output vert(Input i)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.p = TransformObjectToHClip(i.p);
                o.n = i.n;
                return o;
            }
            half4 frag(Output i):SV_Target
            {
                half3 n = normalize(i.n);
                // Discrete enamel bands on actual bevel normals. Keep the centre
                // flat and matte so highlights never wash across the lettering.
                half facing = -n.z;
                half light = dot(n,half3(-.36,.8,-.48));
                half3 side = _Side.rgb * lerp(.42,.84,smoothstep(-.10,.02,light));
                half3 rim = lerp(_Side.rgb,half3(1,.86,.68),.38*smoothstep(.49,.63,light));
                half3 c = lerp(side,rim,smoothstep(.26,.38,facing));
                c = lerp(c,_BaseColor.rgb,smoothstep(.84,.92,facing));
                return half4(c,1);
            }
            ENDHLSL
        }
    }
}
