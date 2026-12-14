Shader "Formosa/Glove"
{
    Properties
    {
        [MainColor] _BaseColor ("Fabric", Color) = (1,.97,.93,1)
        _Cuff ("Wrist plane", Vector) = (0,0,0,1)
        _Tip ("Index tip", Vector) = (0,-10,0,0)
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
                half4 _BaseColor;
                float4 _Cuff, _Tip;
            CBUFFER_END
            struct Input { float3 p:POSITION; half3 n:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output
            {
                float4 p:SV_POSITION;
                float3 world:TEXCOORD0;
                half3 n:TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input i)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.world = TransformObjectToWorld(i.p);
                o.p = TransformWorldToHClip(o.world);
                o.n = TransformObjectToWorldNormal(i.n);
                return o;
            }
            half4 frag(Output i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 n = normalize(i.n);
                half3 v = GetWorldSpaceNormalizeViewDir(i.world);
                half light = dot(n,half3(-.48,.8,-.36));
                half3 shade = lerp(half3(.46,.46,.5),half3(.79,.79,.82),smoothstep(-.28,-.20,light));
                shade = lerp(shade,1,smoothstep(.26,.35,light));
                float cuff = dot(float4(i.world,1),_Cuff);
                float tip = distance(i.world,_Tip.xyz);
                half trim = 1-smoothstep(.018,.019,cuff);
                trim += smoothstep(.022,.023,cuff)*(1-smoothstep(.025,.026,cuff));
                trim = max(trim,1-smoothstep(.016,.017,tip));
                half3 base = lerp(_BaseColor.rgb,half3(1,.92,.82),trim);
                half edge = smoothstep(.10,.22,abs(dot(v,n)));
                return half4(lerp(half3(.14,.062,.034),base*shade,edge),1);
            }
            ENDHLSL
        }
    }
}
