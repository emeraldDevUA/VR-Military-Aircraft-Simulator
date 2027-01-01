// Lines, letters and areas of the cockpit displays, drawn by DisplayPen.
#ifndef DISPLAY_STROKES_INCLUDED
#define DISPLAY_STROKES_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

struct Attributes
{
    float3 position : POSITION;
    float4 color : COLOR;
    float4 widening : TEXCOORD0; // direction, how much of it runs along the line, side
    float3 along : TEXCOORD1;    // distance along the line, where the line ends, half width
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float2 place : TEXCOORD0;
    nointerpolation float2 shape : TEXCOORD1;
    nointerpolation float4 color : COLOR;
    UNITY_VERTEX_OUTPUT_STEREO
};

// Widens a line to its real width plus an edge in pixels. A line is never thinner than a pixel, it gets fainter instead.
float2 Widen(Attributes input, float pixel, inout Varyings output, float edge = 1.5)
{
    float halfWidth = input.along.z;
    float width = max(halfWidth, 0.5 * pixel);
    float grow = halfWidth < 0.0 ? 0.0 : width + edge * pixel;
    output.color = float4(FastSRGBToLinear(input.color.rgb), halfWidth > 0.0 ? halfWidth / width : 1.0);
    output.place = float2(input.along.x + input.widening.z * grow, input.widening.w * grow);
    output.shape = float2(input.along.y, halfWidth < 0.0 ? -1.0 : width);
    return input.position.xy + input.widening.xy * grow;
}

// How many pixels a point lies outside of its line. Areas have no outside.
float Outside(Varyings input)
{
    float pixel = max(length(float2(ddx(input.place.y), ddy(input.place.y))), 1e-6);
    float along = max(max(-input.place.x, input.place.x - input.shape.x), 0.0);
    float distance = length(float2(along, input.place.y)) - input.shape.y;
    return input.shape.y < 0.0 ? -1.0 : distance / pixel;
}

float Coverage(Varyings input)
{
    return saturate(0.5 - Outside(input)) * input.color.a;
}

#endif
