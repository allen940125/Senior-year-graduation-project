Shader "Custom/URP/HitSlash_NPR"

{

    Properties

    {

        [Header(Colors HDR for Bloom)]

        [HDR] _CoreColor ("Core Color (中心高光白)", Color) = (3.0, 3.0, 3.0, 1.0)

        [HDR] _EdgeColor ("Edge Color (刀光外緣色)", Color) = (0.3, 1.8, 3.0, 1.0)



        [Header(Slash Shape)]

        _SlashThickness ("Slash Thickness (刀光粗細)", Range(0.05, 0.8)) = 0.28

        _ArcCurvature ("Arc Curvature (弧度彎曲)", Range(-0.8, 0.8)) = 0.22

        _CenterSparkIntensity ("Center Spark (撞擊點閃光)", Range(0, 2.0)) = 0.9



        [Header(Runtime Animation)]

        _Progress ("Progress (0~1 由腳本驅動)", Range(0, 1)) = 0.25

    }



    SubShader

    {

        Tags

        {

            "Queue" = "Transparent+50"

            "RenderType" = "Transparent"

            "RenderPipeline" = "UniversalPipeline"

            "IgnoreProjector" = "True"

        }



        Pass

        {

            Name "HitSlashUnlit"

            Tags { "LightMode" = "UniversalForward" }



            Blend SrcAlpha One

            ZWrite Off

            Cull Off



            HLSLPROGRAM

            #pragma vertex vert

            #pragma fragment frag



            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"



            struct Attributes

            {

                float4 positionOS : POSITION;

                float2 uv         : TEXCOORD0;

            };



            struct Varyings

            {

                float4 positionCS : SV_POSITION;

                float2 uv         : TEXCOORD0;

            };



            CBUFFER_START(UnityPerMaterial)

                half4 _CoreColor;

                half4 _EdgeColor;

                float _SlashThickness;

                float _ArcCurvature;

                float _CenterSparkIntensity;

                float _Progress;

            CBUFFER_END



            Varyings vert(Attributes input)

            {

                Varyings output;

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);

                output.uv = input.uv;

                return output;

            }



            half4 frag(Varyings input) : SV_Target

            {

                // p.x 沿揮擊方向 [-1, 1]，p.y 垂直於揮擊方向 [-1, 1]

                float2 p = input.uv * 2.0 - 1.0;



                // 弧形彎曲

                float y = p.y - _ArcCurvature * (p.x * p.x - 0.5);



                // 兩端收尖的刀鋒輪廓

                float lengthMask = saturate(1.0 - abs(p.x));

                float baseHalfWidth = _SlashThickness * pow(lengthMask, 0.75);

                float currentWidth = baseHalfWidth * (1.0 - _Progress * 0.65);



                // 掃描消散：刀光從尾端追向尖端收尾

                float u01 = input.uv.x;

                float head = smoothstep(0.0, 0.22, _Progress);

                float tail = smoothstep(0.18, 1.0, _Progress);

                float sweepMask = smoothstep(tail - 0.18, tail + 0.06, u01)

                                * (1.0 - smoothstep(head - 0.05, head + 0.08, u01));



                float distY = abs(y);

                float outerMask = 1.0 - smoothstep(currentWidth * 0.3, max(currentWidth, 0.001), distY);

                float coreMask  = 1.0 - smoothstep(currentWidth * 0.08, max(currentWidth * 0.45, 0.001), distY);



                // 撞擊中心瞬間閃光

                float sparkFade = 1.0 - smoothstep(0.0, 0.42, _Progress);

                float spark = exp(-length(p * float2(2.2, 5.5)) * 3.0) * sparkFade * _CenterSparkIntensity;



                float fadeOut = 1.0 - smoothstep(0.75, 1.0, _Progress);

                float alpha = saturate(outerMask * sweepMask + spark) * fadeOut;



                half3 col = lerp(_EdgeColor.rgb, _CoreColor.rgb, saturate(coreMask + spark));

                return half4(col, alpha);

            }

            ENDHLSL

        }

    }

}

