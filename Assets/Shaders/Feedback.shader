Shader "Formosa/Feedback"
{
    Properties
    {
        [MainColor] _BaseColor ("Colour", Color) = (1,1,1,1)
        _Ring ("Ring", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Formosa.hlsl"
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (_Ring < .5) return _BaseColor;
                float2 uv = abs(i.local.xz)*2;
                float r = length(uv);
                if (_Ring > 1.5)
                {
                    float2 corner = max(uv-.74,0);
                    float edge = length(corner);
                    half3 zone = lerp(_BaseColor.rgb,Cream,smoothstep(.15,.17,edge));
                    zone = lerp(zone,Ink,smoothstep(.19,.21,edge));
                    return half4(zone, (.23+.77*smoothstep(.03,.05,edge))*(1-smoothstep(.23,.25,edge)));
                }
                half3 c = lerp(Cream,_BaseColor.rgb,smoothstep(.75,.79,r));
                c = lerp(c,Ink,smoothstep(.91,.95,r));
                return half4(c,_BaseColor.a*smoothstep(.68,.71,r));
            }
            ENDHLSL
        }
    }
}
