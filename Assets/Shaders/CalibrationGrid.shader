Shader "Formosa/CalibrationGrid"
{
    Properties
    {
        [MainColor] _BaseColor ("Accent", Color) = (1,.55,.2,1)
        _Ring ("Progress", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+4" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Formosa.hlsl"
            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p = i.local.xy * float2(560,320);
                float2 q = abs(p)-float2(229,109);
                float d = length(max(q,0))+min(max(q.x,q.y),0)-28;
                float r = length(frac(p/24+.5)-.5)*24;
                float aa = max(fwidth(p.x),.65);
                float wave = smoothstep(-.09,.09,_Ring - (d+137)/137);
                float dotMask = (1-smoothstep(1.85-aa,1.85+aa,r))*(1-smoothstep(-8,-3,d));
                float rim = 1-smoothstep(1,3,abs(d));
                float glow = exp2(-abs(d)*.21)*smoothstep(.38,.96,_Ring);
                float opacity = max(.22+.66*wave,.3)*dotMask + .46*glow + rim*(.35+.6*_Ring);
                half3 color = lerp(Cream,_BaseColor.rgb,saturate(wave*.8+glow));
                return half4(lerp(color,Cream,rim*.55),saturate(opacity));
            }
            ENDHLSL
        }
    }
}
