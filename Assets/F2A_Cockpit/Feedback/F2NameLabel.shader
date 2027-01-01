// Dark plate and letters of the name labels in one draw call. Behind other things the label is only shown weakly.
Shader "F-2 Cockpit/Name Label"
{
    Properties
    {
        [NoScaleOffset] _Letters("Letters", 2D) = "black" {}
        _PlateColor("Plate", Color) = (0.015, 0.022, 0.028, 0.86)
        _LineColor("Edge", Color) = (0.25, 0.9, 0.82, 1)
        _Alpha("Alpha", Range(0, 1)) = 1
        _Hidden("Alpha behind other things", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+50" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
            #pragma multi_compile_instancing
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            TEXTURE2D(_Letters);
            SAMPLER(sampler_Letters);

            CBUFFER_START(UnityPerMaterial)
                float4 _PlateColor;
                float4 _LineColor;
                float _Alpha;
                float _Hidden;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 uv : TEXCOORD0;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                float4 color : TEXCOORD1;
                float eyeDepth : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformWorldToHClip(TransformObjectToWorld(input.positionOS));
                output.uv = input.uv;
                output.color = input.color;
                output.eyeDepth = output.positionCS.w;
                return output;
            }

            // Letters: uv is the place in the picture. Plate: xy is the place on the plate, zw its half size.
            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float4 color;
                if (input.uv.z > 0.0)
                {
                    const float radius = 0.5;
                    float2 q = abs(input.uv.xy) - input.uv.zw + radius;
                    float edge = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
                    float pixel = max(fwidth(edge), 1e-5);
                    float shape = saturate(0.5 - edge / pixel);
                    float outline = shape * saturate(0.5 + (edge + 0.11) / pixel) * 0.65;
                    color = float4(lerp(_PlateColor.rgb, _LineColor.rgb, outline), 1.0) * shape * _PlateColor.a;
                }
                else
                {
                    // The picture holds 16 pixels from "well outside" to "well inside" of a letter.
                    float2 pixels = fwidth(input.uv.xy) * 1024.0;
                    float sharpness = max(16.0 / max(max(pixels.x, pixels.y), 1e-5), 1.0);
                    float distance = SAMPLE_TEXTURE2D(_Letters, sampler_Letters, input.uv.xy).r - 0.5;
                    color = float4(input.color.rgb, 1.0) * saturate(distance * sharpness + 0.5);
                }
                float scene = LinearEyeDepth(LoadCameraDepth(uint2(input.positionCS.xy)), _ZBufferParams);
                float hidden = saturate((input.eyeDepth - scene) * 100.0);
                return color * (_Alpha * lerp(1.0, _Hidden, hidden));
            }
            ENDHLSL
        }
    }
}
