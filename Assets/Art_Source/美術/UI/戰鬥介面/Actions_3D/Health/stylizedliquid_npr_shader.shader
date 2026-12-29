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
        _MinBound ("Min Bound (瓶底相對中心 Y)", Float) = -0.5
        _MaxBound ("Max Bound (瓶頂相對中心 Y)", Float) = 0.5
        [Toggle(_USE_WORLD_UP)] _UseWorldUp ("Keep Level With Gravity (旋轉時保持水平)", Float) = 1

        [Header(Surface Foam)]
        _FoamColor ("Foam / Edge Color (液面邊緣線)", Color) = (0.85, 0.98, 1.0, 1.0)
        _FoamWidth ("Foam Width (邊緣線寬度)", Range(0, 0.15)) = 0.03

        [Header(NPR Lighting and Rim)]
        _ShadowColor ("Shadow Color", Color) = (0.55, 0.65, 0.85, 1.0)
        _ShadowThreshold ("Shadow Threshold", Range(-1, 1)) = 0.0
        _ShadowSmoothness ("Shadow Smoothness", Range(0.001, 0.5)) = 0.05
        [HDR] _RimColor ("Rim Color (內部微發光)", Color) = (0.35, 0.9, 1.0, 1.0)
        _RimPower ("Rim Power", Range(0.5, 8.0)) = 3.0

        [Header(Optional Wobble)]
        _WobbleX ("Wobble X", Float) = 0.0
        _WobbleZ ("Wobble Z", Float) = 0.0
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
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float  fillHeight : TEXCOORD3;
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
                output.positionOS = input.positionOS.xyz;
                output.positionWS = posInputs.positionWS;
                output.normalWS   = TransformObjectToWorldNormal(input.normalOS);

                // 計算相對於物件原點的高度（用來裁切液面）
                #if defined(_USE_WORLD_UP)
                    float3 objectOriginWS = TransformObjectToWorld(float3(0, 0, 0));
                    float3 relPos = posInputs.positionWS - objectOriginWS;
                #else
                    float3 relPos = input.positionOS.xyz;
                #endif

                // 加入晃動傾斜偏移
                output.fillHeight = relPos.y + relPos.x * _WobbleX + relPos.z * _WobbleZ;
                return output;
            }

            half4 frag(Varyings input, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                float range = max(_MaxBound - _MinBound, 0.0001);
                float normalizedHeight = (input.fillHeight - _MinBound) / range;

                // ★ 裁切掉高於目前液位的部分（0 = 全空，1 = 全滿）
                clip(_FillAmount - normalizedHeight);

                // ★ 背面：當作切開後看到的「實心液面頂部」
                if (!isFrontFace)
                {
                    return half4(_TopColor.rgb, 1.0);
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
