Shader "25Capstone/Effects/Guard Ripple"
{
    Properties
    {
        _DistortionStrength ("Distortion Strength", Range(0, 0.03)) = 0.009
        _Opacity ("Opacity", Range(0, 1)) = 0.85
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _DistortionStrength;
                float _Opacity;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half remainingLife : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                output.remainingLife = input.color.a;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 radial = input.uv * 2.0 - 1.0;
                float radius = length(radial);

                // 파티클 알파(1→0)로 고리의 반경을 키우고 왜곡을 약하게 만든다.
                float life = saturate(input.remainingLife);
                float waveRadius = lerp(0.24, 0.78, 1.0 - life);
                float ring = 1.0 - smoothstep(0.0, 0.18, abs(radius - waveRadius));
                float strength = ring * life;

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float2 radialDirection = radial / max(radius, 0.0001);
                float aspectCorrection = _ScaledScreenParams.y / _ScaledScreenParams.x;
                float2 offset = radialDirection * float2(aspectCorrection, 1.0)
                    * (_DistortionStrength * strength);

                half3 sceneColor = SampleSceneColor(saturate(screenUV + offset));
                half3 highlight = half3(1.0, 0.76, 0.42) * (0.12 * strength);
                return half4(sceneColor + highlight, strength * _Opacity);
            }
            ENDHLSL
        }
    }
}
