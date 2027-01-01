// Light around a small control. It falls on everything near the part, also on the finger that covers it.
Shader "F-2 Cockpit/Control Halo"
{
    Properties
    {
        _Color("Colour", Color) = (0.25, 0.9, 0.82, 1)
        _Strength("Strength", Range(0, 1)) = 0
        _Width("Width in metres", Float) = 0.0055
        _BoxSize("Size of the box", Vector) = (0.05, 0.05, 0.05, 0)
        _HalfSize("Half size of the part", Vector) = (0.01, 0.01, 0.01, 0)
        _Round("Axis and radius of a round part", Vector) = (0, 0, 1, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+41" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
            #pragma multi_compile_instancing
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _BoxSize;
                float4 _HalfSize;
                float4 _Round;
                float _Strength;
                float _Width;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformWorldToHClip(TransformObjectToWorld(input.positionOS));
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                // The point of the cockpit that is seen here, measured from the middle of the part.
                float depth = LoadCameraDepth(uint2(input.positionCS.xy));
                float3 seen = ComputeWorldSpacePosition(input.positionCS.xy * _ScreenSize.zw, depth, UNITY_MATRIX_I_VP);
                float3 local = TransformWorldToObject(seen) * _BoxSize.xyz;
                float away;
                if (_Round.w > 0.0)
                {
                    float along = dot(local, _Round.xyz);
                    float2 past = float2(length(local - along * _Round.xyz) - _Round.w, abs(along) - dot(abs(_Round.xyz), _HalfSize.xyz));
                    away = length(max(past, 0.0));
                }
                else
                {
                    // A box with round corners.
                    float corner = 0.5 * min(_HalfSize.x, min(_HalfSize.y, _HalfSize.z));
                    away = max(length(max(abs(local) - _HalfSize.xyz + corner, 0.0)) - corner, 0.0);
                }
                float inside = saturate(1.0 - away / (2.6 * _Width));
                float light = _Strength * exp(-Sq(away / _Width)) * inside;
                return float4(_Color.rgb * light * 0.55, light * 0.3);
            }
            ENDHLSL
        }
    }
}
