Shader "ZBD/DayNightSky"
{
    // 낮/밤 지면(탑다운 배경) 그라데이션을 전역 _GlobalDayNight(0=낮, 1=밤)로 블렌딩.
    // DayNightController가 Shader.SetGlobalFloat로 구동한다.
    Properties
    {
        _DayTop ("Day Top", Color) = (0.38, 0.44, 0.30, 1)
        _DayBottom ("Day Bottom", Color) = (0.32, 0.37, 0.25, 1)
        _NightTop ("Night Top", Color) = (0.05, 0.06, 0.13, 1)
        _NightBottom ("Night Bottom", Color) = (0.03, 0.04, 0.09, 1)
        _SunsetTint ("Sunset Tint", Color) = (0.95, 0.45, 0.25, 1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Background" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _GlobalDayNight; // 전역: 0=낮, 1=밤

            CBUFFER_START(UnityPerMaterial)
            half4 _DayTop;
            half4 _DayBottom;
            half4 _NightTop;
            half4 _NightBottom;
            half4 _SunsetTint;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half t = saturate(_GlobalDayNight);

                half4 dayColor = lerp(_DayBottom, _DayTop, input.uv.y);
                half4 nightColor = lerp(_NightBottom, _NightTop, input.uv.y);
                half4 color = lerp(dayColor, nightColor, t);

                // 전환 중간(해질녘/동트기)에 지평선 부근 주황 틴트
                half sunset = t * (1.0h - t) * 4.0h;           // 0→1→0 곡선
                half horizon = 1.0h - input.uv.y;               // 아래쪽일수록 강하게
                color.rgb = lerp(color.rgb, _SunsetTint.rgb, sunset * horizon * 0.6h);

                return color;
            }
            ENDHLSL
        }
    }
}
