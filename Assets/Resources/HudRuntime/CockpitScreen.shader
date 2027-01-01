// A page on one of the cockpit screens. Its brightness does not depend on the light outside.
Shader "F-2 Cockpit/Screen"
{
    Properties
    {
        _Brightness("Brightness", Range(0, 2)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+30" }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
            #pragma multi_compile_instancing
            #pragma vertex Vert
            #pragma fragment Frag

            #include "DisplayStrokes.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Brightness;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float depth = TransformWorldToHClip(TransformObjectToWorld(input.position)).w;
                float unit = length(TransformObjectToWorldDir(float3(1, 0, 0), false));
                float pixel = 2.0 * depth * _ScreenSize.w / (abs(UNITY_MATRIX_P._m11) * unit);
                float2 place = Widen(input, pixel, output);
                output.positionCS = TransformWorldToHClip(TransformObjectToWorld(float3(place, input.position.z)));
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return float4(input.color.rgb * _Brightness, Coverage(input));
            }
            ENDHLSL
        }
    }
}
