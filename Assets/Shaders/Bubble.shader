Shader "Formosa/Pearl Bubble"
{
    Properties { [MainColor] _BaseColor ("Tint", Color) = (.35,.8,1,.55) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" "RenderType"="Transparent" }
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
                half3 n = normalize(i.normalWS);
                half3 v = normalize(i.viewWS);
                half f = saturate(dot(n,v));
                half3 right = normalize(cross(v, half3(0,1,0)));
                half2 p = half2(dot(n,right),dot(n,cross(right,v)));
                half sheen = .5 + .5*sin(4*p.x + 3*p.y + _Time.y*1.6);
                half3 pearl = lerp(_BaseColor.rgb,Cream,.14+.32*sheen);
                half3 rgb = _BaseColor.rgb * (.78+.32*p.y);
                rgb = lerp(rgb,pearl,1-smoothstep(.50,.76,f));
                rgb = lerp(Cream,rgb,smoothstep(.43,.48,f));
                rgb = lerp(Ink,rgb,smoothstep(.28,.33,f));
                half2 d = (p-half2(-.34,.51))*half2(5,10);
                d.y -= .85*d.x;
                half glint = 1-smoothstep(.78,1,length(d));
                glint += 1-smoothstep(.054,.075,length(p-half2(-.58,.29)));
                half alpha = lerp(1,_BaseColor.a,smoothstep(.52,.85,f));
                return half4(lerp(rgb,1,glint),max(glint,alpha));
            }
            ENDHLSL
        }
    }
}
