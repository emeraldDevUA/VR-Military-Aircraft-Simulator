// The picture of the head-up display. Every symbol lies in a fixed direction from the nose, infinitely far away,
// so it stays on the horizon when the head moves, and both eyes see it there. It is visible only through the glass.
Shader "F-2 Cockpit/Head-Up Display"
{
    Properties
    {
        _Color("Colour", Color) = (0.1, 1, 0.3, 1)
        _Brightness("Brightness", Range(0, 4)) = 1
        _Shade("Brightest background beside a symbol", Range(0, 2)) = 0.2
        _Plane("Glass: depth at the middle, slope", Vector) = (0.6, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+35" }

        ZWrite Off
        ZTest LEqual
        Cull Off

        Stencil
        {
            Ref 64
            ReadMask 64
            Comp Equal
        }

        HLSLINCLUDE
        #pragma target 4.5
        #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch
        #pragma multi_compile_instancing
        #pragma vertex Vert
        #pragma fragment Frag

        #include "DisplayStrokes.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _Color;
            float4 _Plane;
            float _Brightness;
            float _Shade;
        CBUFFER_END

        Varyings Project(Attributes input, float edge)
        {
            Varyings output = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            const float degree = 0.01745329;
            float pixel = 2.0 * _ScreenSize.w / (abs(UNITY_MATRIX_P._m11) * degree);
            float3 direction = float3(Widen(input, pixel, output, edge) * degree, 1.0);

            float3 eyeWorld = UNITY_MATRIX_I_V._14_24_34;
            float3 eye = TransformWorldToObject(eyeWorld);
            float reach = (_Plane.x + _Plane.y * eye.y - eye.z) / (direction.z - _Plane.y * direction.y);
            output.positionCS = TransformWorldToHClip(eyeWorld + TransformObjectToWorldDir(direction, false) * reach);
            if (reach <= 0.0)
                output.positionCS = float4(2, 2, 2, 1);
            return output;
        }
        ENDHLSL

        // First it dims a bright background right beside the symbols, so that they stay readable on snow and clouds.
        // HDRP draws this pass before ForwardOnly because of its LightMode. It must not be named TransparentBackface as well:
        // HDRP removes such passes from a built game.
        Pass
        {
            Name "Shade"
            Tags { "LightMode" = "TransparentBackface" }

            Blend One One
            BlendOp Min
            ColorMask RGB

            HLSLPROGRAM
            #define EDGE_PIXELS 4.0

            Varyings Vert(Attributes input)
            {
                return Project(input, EDGE_PIXELS);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float away = saturate(Outside(input) / EDGE_PIXELS);
                return float4((_Shade + 4.0 * away * away).xxx, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }

            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            Varyings Vert(Attributes input)
            {
                return Project(input, 1.5);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return float4(_Color.rgb * _Brightness, Coverage(input));
            }
            ENDHLSL
        }
    }
}
