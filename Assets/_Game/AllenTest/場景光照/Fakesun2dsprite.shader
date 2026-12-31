Shader "Custom/URP/FakeSun2DSprite"
{
    Properties
    {
        [Header(Base)]
        _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        [Header(Lighting Mode)]
        [Toggle] _UseGlobalSun ("Use Global Fake Sun (Off = Main Directional Light)", Float) = 1
        _SunInfluence ("Sun Influence", Range(0, 1)) = 1.0
        _AmbientColor ("Ambient Tint", Color) = (0.32, 0.36, 0.52, 1)

        [Header(Shadow and Toon Ramp)]
        _ShadowTint ("Shadow Tint (背光面顏色)", Color) = (0.28, 0.32, 0.55, 1)
        _ShadowThreshold ("Shadow Threshold", Range(0, 1)) = 0.45
        _ShadowSmoothness ("Shadow Smoothness (0 = 硬邊)", Range(0.001, 0.5)) = 0.15

        [Header(Normal Optional)]
        [Toggle] _UseNormalMap ("Use Normal Map", Float) = 0
        [NoScaleOffset] _NormalMap ("Normal Map", 2D) = "bump" {}
        _NormalStrength ("Normal Strength", Range(0, 3)) = 1.0
        _FakeNormalStrength ("Fake UV Curve (無貼圖時假立體度)", Range(0, 2)) = 0.65

        [Header(Directional Sun Rim)]
        [Toggle] _UseRim ("Enable Rim Light", Float) = 1
        _RimColor ("Rim Color", Color) = (0.65, 0.95, 1.0, 1.0)
        _RimIntensity ("Rim Intensity", Range(0, 4)) = 1.2
        _RimWidth ("Rim Width (Pixels)", Range(0, 4)) = 1.0

        [Header(Emission)]
        [Toggle] _UseEmission ("Enable Emission", Float) = 0
        [Toggle] _EmissionFollowMainTex ("Use MainTex as Emission Mask", Float) = 1
        [NoScaleOffset] _EmissionMap ("Emission Mask (RGB)", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission Color (HDR)", Color) = (0, 0, 0, 1)
        _EmissionStrength ("Emission Strength", Range(0, 5)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "FakeSun2DForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float3 positionWS  : TEXCOORD1;
                float3 normalWS    : TEXCOORD2;
                float4 tangentWS   : TEXCOORD3;
                float4 color       : COLOR;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);

            TEXTURE2D(_EmissionMap);
            SAMPLER(sampler_EmissionMap);

            // Global properties driven by FakeSunController.cs (outside UnityPerMaterial)
            float4 _FakeSunPos;
            float4 _FakeSunColor;
            float  _FakeSunRadius;
            float  _FakeSunIntensity;
            float  _FakeSunActive;
            float  _FakeSunDebugMode;

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _MainTex_TexelSize;
                float4 _Color;

                float  _UseGlobalSun;
                float  _SunInfluence;
                float4 _AmbientColor;

                float4 _ShadowTint;
                float  _ShadowThreshold;
                float  _ShadowSmoothness;

                float  _UseNormalMap;
                float  _NormalStrength;
                float  _FakeNormalStrength;

                float  _UseRim;
                float4 _RimColor;
                float  _RimIntensity;
                float  _RimWidth;

                float  _UseEmission;
                float  _EmissionFollowMainTex;
                float4 _EmissionColor;
                float  _EmissionStrength;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs  = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                output.positionHCS = posInputs.positionCS;
                output.positionWS  = posInputs.positionWS;
                output.normalWS    = normInputs.normalWS;
                output.tangentWS   = float4(normInputs.tangentWS, input.tangentOS.w);
                output.uv          = TRANSFORM_TEX(input.uv, _MainTex);
                output.color       = input.color * _Color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 baseTex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half4 col = baseTex * input.color;

                // Discard fully transparent pixels early
                if (col.a <= 0.001h)
                    discard;

                // 1. Light Direction (L), Color, and Attenuation
                float3 L;
                float3 sunColor;
                float  atten = 1.0;

                if (_UseGlobalSun > 0.5 && _FakeSunActive > 0.5)
                {
                    float3 toSun = _FakeSunPos.xyz - input.positionWS;
                    float  dist  = length(toSun);
                    L        = toSun / max(dist, 0.0001);
                    sunColor = _FakeSunColor.rgb * _FakeSunIntensity;
                    float radius = max(_FakeSunRadius, 0.001);
                    atten    = saturate(1.0 - dist / radius);
                    atten    = atten * atten * (3.0 - 2.0 * atten); // smoothstep falloff
                }
                else
                {
                    // Fallback to URP Main Directional Light
                    Light mainLight = GetMainLight();
                    L        = normalize(mainLight.direction);
                    sunColor = mainLight.color;
                    atten    = 1.0;
                }

                // 2. Build World-Space Normal (Normal Map or Procedural UV Dome)
                float3 N_ws = normalize(input.normalWS);
                float3 T_ws = normalize(input.tangentWS.xyz);
                float3 B_ws = normalize(cross(N_ws, T_ws) * (input.tangentWS.w >= 0.0 ? 1.0 : -1.0));

                float3 normalTS;
                if (_UseNormalMap > 0.5)
                {
                    normalTS = UnpackNormalScale(
                        SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv),
                        _NormalStrength
                    );
                }
                else
                {
                    // Procedural hemisphere normal using UV (0..1) so flat sprites still get lit/shadow sides
                    float2 centered = (input.uv - 0.5) * 2.0 * _FakeNormalStrength;
                    normalTS = normalize(float3(centered.x, centered.y, 1.0));
                }

                float3 N = normalize(normalTS.x * T_ws + normalTS.y * B_ws + normalTS.z * N_ws);

                // Ensure normal faces the camera side for double-sided 2D sprites
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                if (dot(N_ws, viewDirWS) < 0.0)
                    N = -N;

                // 3. Half-Lambert NdotL -> Stylized Toon/Smooth Lit vs Shadow Mask
                float ndotl = dot(N, L) * 0.5 + 0.5;
                float litMask = smoothstep(
                    _ShadowThreshold - _ShadowSmoothness,
                    _ShadowThreshold + _ShadowSmoothness,
                    ndotl
                ) * atten;

                // 4. Directional Sun Rim Light (checks neighbor pixel alpha toward the sun)
                float sunRim = 0.0;
                if (_UseRim > 0.5 && _RimWidth > 0.001)
                {
                    float2 sunDirTS = float2(dot(L, T_ws), dot(L, B_ws));
                    float  sunDirLen = length(sunDirTS);

                    // Soft normalization prevents wild angle flips when the sun is very close
                    float2 safeDir = sunDirTS / max(sunDirLen, 0.25);
                    float2 offsetUV = input.uv + safeDir * _MainTex_TexelSize.xy * _RimWidth;

                    // Clamp to [0, 1] so stretched/atlas UVs don't pull out-of-bounds pixels
                    float inBounds = step(0.0, offsetUV.x) * step(offsetUV.x, 1.0)
                                   * step(0.0, offsetUV.y) * step(offsetUV.y, 1.0);
                    half neighborAlpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, saturate(offsetUV)).a;

                    sunRim = saturate(baseTex.a - neighborAlpha) * inBounds * saturate(sunDirLen * 2.0)
                           * atten * _SunInfluence;
                }

                // 5. Combine Lighting
                float3 shadowCol = col.rgb * max(_ShadowTint.rgb, _AmbientColor.rgb * 0.5);
                float3 litCol    = col.rgb * lerp(float3(1, 1, 1), sunColor, _SunInfluence);
                float3 rimRGB    = _RimColor.rgb * sunColor * (sunRim * _RimIntensity);
                float3 finalRGB  = lerp(shadowCol, litCol, lerp(1.0, litMask, _SunInfluence)) + rimRGB;

                // 6. Optional Emission (HDR ready)
                float3 emissionRGB = float3(0.0, 0.0, 0.0);
                if (_UseEmission > 0.5)
                {
                    float3 emMask = (_EmissionFollowMainTex > 0.5)
                        ? baseTex.rgb
                        : SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb;

                    emissionRGB = emMask * _EmissionColor.rgb * _EmissionStrength;
                    finalRGB += emissionRGB;
                }

                // 7. Global Debug View (driven by FakeSunDebugManager.cs)
                int debugMode = (int)round(_FakeSunDebugMode);
                if (debugMode == 1)      return half4(col.rgb, col.a);                      // BaseColor
                else if (debugMode == 2) return half4(emissionRGB, col.a);                  // Emission
                else if (debugMode == 3) return half4(shadowCol, col.a);                    // Shadow
                else if (debugMode == 4) return half4(litMask.xxx, col.a);                  // LitMask
                else if (debugMode == 5) return half4(ndotl.xxx, col.a);                    // NdotL (Half-Lambert)
                else if (debugMode == 6) return half4(N * 0.5 + 0.5, col.a);                // World Normal
                else if (debugMode == 7) return half4(rimRGB, col.a);                       // Rim
                else if (debugMode == 8) return half4(atten.xxx, col.a);                    // Attenuation

                return half4(finalRGB, col.a);
            }
            ENDHLSL
        }
    }

    FallBack "Sprites/Default"
}
