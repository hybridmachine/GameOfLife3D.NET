#version 330 core

in vec3 vWorldPosition;
in vec3 vNormal;
in float vGenerationT;
in float vViewDistance;

uniform bool uColorCycling;
uniform vec3 uSolidColor;
uniform float uTime;
uniform float uMinY;
uniform float uMaxY;
uniform vec3 uLightDir;

// Fog
uniform bool uFogEnabled;
uniform float uFogStart;
uniform float uFogEnd;
uniform vec3 uFogColor;

// Clip plane
uniform bool uClipEnabled;
uniform float uClipY;

// Generation fade-in
uniform float uFadeGeneration;
uniform float uFadeOpacity;

// Global alpha (cinematic falling-cells fade-out)
uniform float uGlobalAlpha;

out vec4 FragColor;

#include "gradient.glsl"

void main()
{
    // Clip plane
    if (uClipEnabled && vWorldPosition.y > uClipY)
        discard;

    vec3 baseColor;
    if (uColorCycling)
    {
        baseColor = computeGradientColor(vWorldPosition.y, uMinY, uMaxY, uTime);
    }
    else
    {
        baseColor = uSolidColor;
    }

    // Simple directional lighting
    vec3 normal = normalize(vNormal);
    float ambient = 0.4;
    float diffuse = max(dot(normal, normalize(uLightDir)), 0.0) * 0.6;
    vec3 lit = baseColor * (ambient + diffuse);

    float alpha = 1.0;

    // Generation fade-in
    if (uFadeGeneration >= 0.0 && abs(vGenerationT - uFadeGeneration) < 0.5)
        alpha *= uFadeOpacity;

    // Fog
    if (uFogEnabled)
    {
        float fogFactor = clamp((vViewDistance - uFogStart) / (uFogEnd - uFogStart), 0.0, 1.0);
        lit = mix(lit, uFogColor, fogFactor);
    }

    FragColor = vec4(lit, alpha * uGlobalAlpha);
}
