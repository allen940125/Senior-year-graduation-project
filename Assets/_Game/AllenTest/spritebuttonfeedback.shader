Shader "Custom/URP/SpriteButtonFeedback"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)

        [Header(Feedback Controls)]
        _Brightness ("Brightness (Hover / Press 提亮)", Range(0, 3)) = 1.0
        [HDR] _FlashColor ("Flash Color (點擊 / 鎖定閃色)", Color) = (1, 1, 1, 1)
        _FlashAmount ("Flash Amount (閃色強度)", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
            "CanUseSpriteAtlas" = "True"
            "PreviewType" = "Plane"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        struct Attributes
        {
            float3 positionOS : POSITION;
            float4 color      : COLOR;
            float2 uv         : TEXCOORD0;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            half4  color      : COLOR;
            float2 uv         : TEXCOORD0;
        };

        TEXTURE2D(_MainTex);
        SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            half4  _Color;
            half   _Brightness;
            half4  _FlashColor;
            half   _FlashAmount;
        CBUFFER_END

        Varyings SpriteFeedbackVert(Attributes IN)
        {
            Varyings OUT;
            OUT.positionCS = TransformObjectToHClip(IN.positionOS);
            OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
            OUT.color = IN.color * _Color;
            return OUT;
        }

        half4 SpriteFeedbackFrag(Varyings IN) : SV_Target
        {
            half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv) * IN.color;

            // Hover / Press 整體提亮（>1 搭配 Bloom 可微發光）
            half3 rgb = tex.rgb * _Brightness;

            // 點擊閃白 / 鎖定閃紅（覆蓋式混色，不影響原本透明度）
            rgb = lerp(rgb, _FlashColor.rgb, saturate(_FlashAmount));

            return half4(rgb, tex.a);
        }
        ENDHLSL

        // 相容 URP 2D Renderer
        Pass
        {
            Name "Universal2D"
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex SpriteFeedbackVert
            #pragma fragment SpriteFeedbackFrag
            ENDHLSL
        }

        // 相容 URP 3D Renderer（2D/3D 混合場景可直接渲染）
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex SpriteFeedbackVert
            #pragma fragment SpriteFeedbackFrag
            ENDHLSL
        }
    }
}
