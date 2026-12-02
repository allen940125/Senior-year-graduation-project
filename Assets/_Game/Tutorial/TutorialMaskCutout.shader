Shader "Custom/UI/TutorialMaskCutout"
{
    Properties
    {
        _Color ("Mask Color", Color) = (0, 0, 0, 0.65)
        _HoleRect ("Hole Rect (minX, minY, maxX, maxY)", Vector) = (0, 0, 0, 0)
        _Softness ("Edge Softness", Range(0.001, 0.05)) = 0.01
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define MAX_HOLES 8

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _HoleRect;
                float4 _HoleRects[MAX_HOLES];
                int _HoleCount;
                float _Softness;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            float CalcHoleAlpha(float4 rect, float2 uv, float softness)
            {
                // 若 rect 為全 0 或無效矩形，回傳 1（不挖洞）
                if (rect.z <= rect.x || rect.w <= rect.y)
                {
                    return 1.0;
                }

                float2 d = max(rect.xy - uv, uv - rect.zw);
                float dist = length(max(d, 0.0));
                return smoothstep(0.0, softness, dist);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float alphaMask = 1.0;

                if (_HoleCount > 0)
                {
                    int count = min(_HoleCount, MAX_HOLES);
                    for (int i = 0; i < count; i++)
                    {
                        alphaMask = min(alphaMask, CalcHoleAlpha(_HoleRects[i], input.uv, _Softness));
                    }
                }
                else
                {
                    // 相容單一 _HoleRect 呼叫
                    alphaMask = CalcHoleAlpha(_HoleRect, input.uv, _Softness);
                }

                return half4(_Color.rgb, _Color.a * alphaMask);
            }
            ENDHLSL
        }
    }
}