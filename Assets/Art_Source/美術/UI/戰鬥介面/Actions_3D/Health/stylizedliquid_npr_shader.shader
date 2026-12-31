Shader "Custom/URP/StylizedLiquid_NPR"

{

    Properties

    {

        [Header(Liquid Colors)]

        _LiquidColor ("Liquid Color (Top / Body)", Color) = (0.15, 0.78, 1.0, 1.0)

        _BottomColor ("Liquid Bottom Color", Color) = (0.04, 0.35, 0.85, 1.0)

        _TopColor ("Top Surface Color (切面液面色)", Color) = (0.55, 0.93, 1.0, 1.0)



        [Header(Fill Control)]

        _FillAmount ("Fill Amount (液位)", Range(0, 1)) = 0.5

        _MinBound ("Min Bound (由腳本自動更新)", Float) = -0.5

        _MaxBound ("Max Bound (由腳本自動更新)", Float) = 0.5

        [Toggle(_USE_WORLD_UP)] _UseWorldUp ("Keep Level With Gravity (旋轉時保持水平)", Float) = 1



        [Header(Surface Foam)]

        _FoamColor ("Foam / Edge Color (液面邊緣線)", Color) = (0.85, 0.98, 1.0, 1.0)

        _FoamWidth ("Foam Width (邊緣線寬度)", Range(0, 0.15)) = 0.03



        [Header(Surface Waves)]

        _IdleWaveScale ("Idle Wave Scale (靜止時水波比例，0=完全平靜)", Range(0, 1)) = 0.0

        _WaveAmplitude ("Wave Amplitude (水波高度)", Range(0, 0.2)) = 0.035

        _WaveFrequency ("Wave Frequency (水波密度)", Range(0.5, 25.0)) = 6.0

        _WaveSpeed ("Wave Speed (水波流速)", Range(0, 12.0)) = 3.5

        _WaveMotionBoost ("Motion Wave Boost (晃動時波浪放大倍率)", Range(0, 5.0)) = 2.5



        [Header(NPR Lighting and Rim)]

        _ShadowColor ("Shadow Color", Color) = (0.55, 0.65, 0.85, 1.0)

        _ShadowThreshold ("Shadow Threshold", Range(-1, 1)) = 0.0

        _ShadowSmoothness ("Shadow Smoothness", Range(0.001, 0.5)) = 0.05

        [HDR] _RimColor ("Rim Color (內部微發光)", Color) = (0.35, 0.9, 1.0, 1.0)

        _RimPower ("Rim Power", Range(0.5, 8.0)) = 3.0



        [Header(Dynamic Wobble)]

        _WobbleX ("Wobble X (由腳本驅動)", Float) = 0.0

        _WobbleZ ("Wobble Z (由腳本驅動)", Float) = 0.0

    }



    SubShader

    {

        Tags

        {

            "Queue" = "Geometry"

            "RenderType" = "Opaque"

            "RenderPipeline" = "UniversalPipeline"

        }



        Pass

        {

            Name "ForwardLit"

            Tags { "LightMode" = "UniversalForward" }



            // ★ 關鍵：關閉背面剔除，才能把切掉上半部後露出的背面畫成「假液面頂部」

            Cull Off

            ZWrite On



            HLSLPROGRAM

            #pragma vertex vert

            #pragma fragment frag

            #pragma shader_feature_local _USE_WORLD_UP



            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"



            struct Attributes

            {

                float4 positionOS : POSITION;

                float3 normalOS   : NORMAL;

            };



            struct Varyings

            {

                float4 positionCS : SV_POSITION;

                float3 positionWS : TEXCOORD0;

                float3 normalWS   : TEXCOORD1;

                float3 relPos     : TEXCOORD2;

            };



            CBUFFER_START(UnityPerMaterial)

                half4 _LiquidColor;

                half4 _BottomColor;

                half4 _TopColor;

                half4 _FoamColor;

                half  _FoamWidth;



                float _FillAmount;

                float _MinBound;

                float _MaxBound;



                float _IdleWaveScale;

                float _WaveAmplitude;

                float _WaveFrequency;

                float _WaveSpeed;

                float _WaveMotionBoost;



                half4 _ShadowColor;

                half  _ShadowThreshold;

                half  _ShadowSmoothness;

                half4 _RimColor;

                half  _RimPower;



                float _WobbleX;

                float _WobbleZ;

            CBUFFER_END



            Varyings vert(Attributes input)

            {

                Varyings output;

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);



                output.positionCS = posInputs.positionCS;

                output.positionWS = posInputs.positionWS;

                output.normalWS   = TransformObjectToWorldNormal(input.normalOS);



                // 計算相對於物件原點的位置，交給 fragment 做逐像素波浪裁切（低面數模型也很滑順）

                #if defined(_USE_WORLD_UP)

                    float3 objectOriginWS = TransformObjectToWorld(float3(0, 0, 0));

                    output.relPos = posInputs.positionWS - objectOriginWS;

                #else

                    output.relPos = input.positionOS.xyz;

                #endif



                return output;

            }



            half4 frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target

            {

                // ★ 關鍵：液位為 0 時直接全部裁切，避免晃動／波浪把底部推出假液體殘塊

                clip(_FillAmount - 0.001);



                float3 rp = input.relPos;

                float range = max(_MaxBound - _MinBound, 0.0001);



                // 接近全空時逐步收斂晃動與波浪，避免極低液位時突然出現破片

                float emptyFade = smoothstep(0.0, 0.05, _FillAmount);



                // ★ 只有模型移動／旋轉（有晃動能量）時才起波浪；_IdleWaveScale = 0 時靜止完全平靜

                float sloshEnergy = saturate(length(float2(_WobbleX, _WobbleZ)) * 2.5);

                float waveStrength = (_IdleWaveScale + sloshEnergy * _WaveMotionBoost) * emptyFade;



                float combinedWave = 0.0;

                float waveOffset = 0.0;

                if (waveStrength > 0.001)

                {

                    float waveTime = _Time.y * _WaveSpeed;

                    float wave1 = sin(rp.x * _WaveFrequency + waveTime);

                    float wave2 = sin(rp.z * _WaveFrequency * 0.85 - waveTime * 1.2 + 1.3);

                    float wave3 = sin((rp.x + rp.z) * _WaveFrequency * 1.6 + waveTime * 1.7) * 0.35;

                    combinedWave = (wave1 + wave2 + wave3) * 0.45;

                    waveOffset = combinedWave * _WaveAmplitude * range * waveStrength;

                }



                // 結合重力高度 + 慣性傾斜晃動 + 表面水波

                float wobbleTilt = (rp.x * _WobbleX + rp.z * _WobbleZ) * emptyFade;

                float fillHeight = rp.y + wobbleTilt + waveOffset;

                float normalizedHeight = (fillHeight - _MinBound) / range;



                // ★ 裁切掉高於目前液位的部分（0 = 全空，1 = 全滿）

                clip(_FillAmount - normalizedHeight);



                // ★ 背面：切開後看到的「實心液面頂部」，靜止時不閃動，晃動時才帶水波層次

                if (!isFrontFace)

                {

                    half waveTint = 1.0 + (half)combinedWave * 0.08 * saturate((half)waveStrength);

                    return half4(_TopColor.rgb * waveTint, 1.0);

                }



                // --- 正面：液體側面（漸層 + 液面邊緣線 + NPR 陰影 + Rim 光） ---

                half3 baseCol = lerp(_BottomColor.rgb, _LiquidColor.rgb, saturate(normalizedHeight));



                // 靠近液面邊緣畫一圈亮線（Meniscus / 泡沫感）

                float distToSurface = _FillAmount - normalizedHeight;

                float foamMask = 1.0 - smoothstep(0.0, max(_FoamWidth, 0.0001), distToSurface);

                baseCol = lerp(baseCol, _FoamColor.rgb, foamMask);



                // NPR 賽璐璐陰影

                float3 normalWS = normalize(input.normalWS);

                Light mainLight = GetMainLight();

                float NdotL = dot(normalWS, mainLight.direction);

                float smoothHalf = max(_ShadowSmoothness, 0.001);

                float lightIntensity = smoothstep(_ShadowThreshold - smoothHalf, _ShadowThreshold + smoothHalf, NdotL);



                half3 shadowCol = baseCol * _ShadowColor.rgb;

                half3 litCol = lerp(shadowCol, baseCol * mainLight.color, lightIntensity);



                // Rim 光讓液體在玻璃裡更通透有立體感

                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                float NdotV = saturate(dot(normalWS, viewDirWS));

                half rim = pow(1.0 - NdotV, _RimPower);

                half3 finalCol = litCol + _RimColor.rgb * rim;



                return half4(finalCol, 1.0);

            }

            ENDHLSL

        }

    }

}

