// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Single-scattering atmosphere, written from the published model in
// O'Neil, "Accurate Atmospheric Scattering", GPU Gems 2 ch. 16 (Rayleigh + Mie,
// analytic optical depth via the scale function). Project-authored; it does not
// reuse or imitate any shipped shader.
//
// SPACE CONVENTION. Everything here is in body-mesh-local units: the planet's
// inner radius is 0.5 and the planet centre is the origin. A caller must express
// the camera position and the sun direction in that space (sun direction is a
// unit vector pointing TOWARDS the sun). Radii are in the same units.
//
// Vertex shaders that draw a shell mesh (a unit sphere of radius AT_MESH_RADIUS
// in object space, scaled by outer/inner relative to the body) convert object
// positions to body-local with: bodyPos = objPos * (outerRadius / AT_MESH_RADIUS).
// That is the same as scaling by outer/inner, because outerRadius = 0.5 * outer/inner.

#ifndef PERIAPSIS_ATMOSPHERE_SCATTER_INCLUDED
#define PERIAPSIS_ATMOSPHERE_SCATTER_INCLUDED

#define AT_MESH_RADIUS 0.5

// Parameters of one atmosphere. Filled by the shader (or a terrain shader) from its
// material properties. Named after O'Neil's constants.
struct AtmosphereParams
{
    float3 cameraPos;      // body-local
    float3 sunDir;         // body-local, unit, towards the sun
    float  innerR;         // planet surface radius (0.5 in body-local units)
    float  outerR;         // top of atmosphere, body-local
    float3 invWavelength4; // 1 / lambda^4 per channel (lambda in micrometres)
    float  krESun;         // Kr * ESun
    float  kmESun;         // Km * ESun
    float  kr4PI;          // Kr * 4 * PI
    float  km4PI;          // Km * 4 * PI
    float  scaleDepth;     // scale height as a fraction of the shell thickness (0.25)
    float  g;              // Mie asymmetry (-0.95 sky, -0.75 haze)
    int    samples;        // in-scatter integration steps (5 is the published default)
    float  viewExtinction;    // view-path extinction multiplier with the sun high (1 = pure single scattering)
    float  viewExtinctionLow; // the same with the sun at or below the camera's horizon
    float  absorptionG;       // extra green extinction that scatters nothing back (plan 305, ozone)
};

// Sine of the sun's elevation above the camera's local horizon at which the view-path extinction reaches its
// high-sun value. Below it the multiplier blends towards viewExtinctionLow (plan 240 owner review: at sunset the
// weakened extinction left the sky opposite the sun too bright).
#define AT_VIEW_EXTINCTION_BLEND_SIN 0.26

// The sun's elevation is taken where the view segment starts (the camera on the ground, the entry point seen from
// space), not at the camera itself: from orbit the camera can sit over the night side while the limb it looks at is lit.
float AtmEffectiveViewExtinction(float3 segmentStart, AtmosphereParams p)
{
    float sinElevation = dot(normalize(segmentStart), p.sunDir);
    return lerp(p.viewExtinctionLow, p.viewExtinction, smoothstep(0.0, AT_VIEW_EXTINCTION_BLEND_SIN, sinElevation));
}

// Ray/sphere intersection. rd must be unit length. Returns false on a miss.
// t0 <= t1 are the two roots along the ray; they may be negative (behind the origin).
bool AtmRaySphere(float3 ro, float3 rd, float radius, out float t0, out float t1)
{
    float b = dot(ro, rd);
    float c = dot(ro, ro) - radius * radius;
    float disc = b * b - c;
    if (disc < 0.0)
    {
        t0 = 0.0;
        t1 = 0.0;
        return false;
    }
    float s = sqrt(disc);
    t0 = -b - s;
    t1 = -b + s;
    return true;
}

// Relative density at a height (1 at the surface, falling off exponentially).
float AtmDensity(float height, AtmosphereParams p)
{
    float thickness = p.outerR - p.innerR;
    return exp(-(height - p.innerR) / (p.scaleDepth * thickness));
}

// Rayleigh phase function, normalised so the integral over the sphere is 1.
float AtmPhaseRayleigh(float cosTheta)
{
    return 0.75 * (1.0 + cosTheta * cosTheta);
}

// Mie phase function as used in O'Neil's model (Cornette-Shanks form).
float AtmPhaseMie(float cosTheta, float g)
{
    float g2 = g * g;
    float denom = max(1.0 + g2 - 2.0 * g * cosTheta, 1e-4);
    return 1.5 * ((1.0 - g2) / (2.0 + g2)) * (1.0 + cosTheta * cosTheta) / pow(denom, 1.5);
}

// Optical depth (in shell-thickness units) from a point to the top of the atmosphere along the sun direction, by a short
// march. Replaces O'Neil's scale() polynomial, which is fitted only for a scale depth of 0.25 (plan 240 tuning needed a
// smaller one: at 0.25 of the shell a low sun's path was too short against a high sun's, and sunsets stayed pale).
#define AT_SUN_SAMPLES 4
float AtmSunDepth(float3 pos, AtmosphereParams p)
{
    float t0, t1;
    if (!AtmRaySphere(pos, p.sunDir, p.outerR, t0, t1) || t1 <= 0.0)
    {
        return 0.0;
    }
    float thickness = p.outerR - p.innerR;
    float stepLength = t1 / AT_SUN_SAMPLES;
    float depth = 0.0;
    [unroll]
    for (int j = 0; j < AT_SUN_SAMPLES; j++)
    {
        float3 q = pos + p.sunDir * (stepLength * (j + 0.5));
        depth += AtmDensity(length(q), p);
    }
    return depth * stepLength / thickness;
}

// In-scattered radiance (before exposure) along the segment [tStart, tEnd] of the
// ray origin + t * dir, and the transmittance of that segment. dir must be unit length.
// The segment must lie inside the atmosphere; AtmSkyRadiance does the clipping.
//
// The optical depth from each sample back to the segment start is a running sum along
// the ray, valid for any ray direction. The depth towards the sun is a short march too
// (AtmSunDepth); a sample whose sun ray hits the planet is in shadow.
// An earlier version used the polynomial for the view path too, which is only valid for
// upward rays, and blew up for every ray looking down at the planet (plan 240 review).
float3 AtmInScatterT(float3 origin, float3 dir, float tStart, float tEnd, AtmosphereParams p, out float3 transmittance)
{
    int n = max(p.samples, 1);
    float stepLength = (tEnd - tStart) / (float)n;
    float thickness = p.outerR - p.innerR;
    float scaledStep = stepLength / thickness;
    float3 extinction = p.invWavelength4 * p.kr4PI + p.km4PI + float3(0.0, p.absorptionG, 0.0);
    float viewExtinction = AtmEffectiveViewExtinction(origin + dir * tStart, p);

    float3 samplePoint = origin + dir * (tStart + stepLength * 0.5);
    float3 stepRay = dir * stepLength;
    float3 frontColor = float3(0.0, 0.0, 0.0);
    float viewDepth = 0.0;

    [loop]
    for (int i = 0; i < n; i++)
    {
        float height = length(samplePoint);
        float density = AtmDensity(height, p);
        viewDepth += density * scaledStep * 0.5;

        float s0, s1;
        bool shadowed = AtmRaySphere(samplePoint, p.sunDir, p.innerR, s0, s1) && s1 > 0.0;
        if (!shadowed)
        {
            float sunDepth = AtmSunDepth(samplePoint, p);
            // viewExtinction < 1 stands in for multiple scattering, which refills a long view path with light that
            // single scattering only removes: without it the noon horizon went olive whenever Kr was high enough for an
            // orange sunset (plan 240 tuning). The sun path keeps full extinction, which is what reddens a low sun.
            float3 attenuate = exp(-(sunDepth + viewDepth * viewExtinction) * extinction);
            frontColor += attenuate * (density * scaledStep);
        }
        viewDepth += density * scaledStep * 0.5;
        samplePoint += stepRay;
    }
    transmittance = exp(-viewDepth * viewExtinction * extinction);

    // cosTheta is between the sun direction and the direction back to the viewer (-dir).
    // With g = -0.95 the Mie term peaks when the viewer looks at the sun.
    float cosTheta = dot(p.sunDir, -dir);
    float rayleighPhase = AtmPhaseRayleigh(cosTheta);
    float miePhase = AtmPhaseMie(cosTheta, p.g);

    return frontColor * (p.invWavelength4 * p.krESun * rayleighPhase + p.kmESun * miePhase);
}

float3 AtmInScatter(float3 origin, float3 dir, float tStart, float tEnd, AtmosphereParams p)
{
    float3 unused;
    return AtmInScatterT(origin, dir, tStart, tEnd, p, unused);
}

// In-scattered radiance seen from the camera along dir, out to a surface or shell
// point at distance tMax. The segment:
//   - starts where the ray enters the outer sphere (or at the camera if inside it);
//   - ends at tMax, at the outer sphere, or at the inner sphere where the ray meets the
//     planet surface, whichever comes first.
// Returns 0 when the ray misses the atmosphere.
float3 AtmSkyRadiance(float3 dir, float tMax, AtmosphereParams p)
{
    float outerNear, outerFar;
    if (!AtmRaySphere(p.cameraPos, dir, p.outerR, outerNear, outerFar))
    {
        return float3(0.0, 0.0, 0.0);
    }
    float tStart = max(outerNear, 0.0);
    float tEnd = min(outerFar, tMax);

    float innerNear, innerFar;
    if (AtmRaySphere(p.cameraPos, dir, p.innerR, innerNear, innerFar) && innerNear > tStart)
    {
        tEnd = min(tEnd, innerNear);
    }

    if (tEnd <= tStart)
    {
        return float3(0.0, 0.0, 0.0);
    }
    return AtmInScatter(p.cameraPos, dir, tStart, tEnd, p);
}

// Aerial perspective (plan 240 block 4): the haze between the camera and a surface point. Returns the
// in-scattered radiance along camera -> surfacePos, and the transmittance of that path (multiply the surface colour
// by it). The phase uses p.g, so a caller sets the haze asymmetry there. Returns zero, with transmittance 1, when
// the path misses the atmosphere. The transmittance is the same running optical depth the in-scatter uses.
float3 AtmAerialPerspective(float3 cameraPos, float3 surfacePos, AtmosphereParams p, out float3 transmittance)
{
    transmittance = float3(1.0, 1.0, 1.0);
    float3 toSurface = surfacePos - cameraPos;
    float dist = length(toSurface);
    if (dist < 1e-6)
    {
        return float3(0.0, 0.0, 0.0);
    }
    float3 dir = toSurface / dist;

    float outerNear, outerFar;
    if (!AtmRaySphere(cameraPos, dir, p.outerR, outerNear, outerFar))
    {
        return float3(0.0, 0.0, 0.0);
    }
    float tStart = max(outerNear, 0.0);
    float tEnd = min(outerFar, dist);
    float innerNear, innerFar;
    if (AtmRaySphere(cameraPos, dir, p.innerR, innerNear, innerFar) && innerNear > tStart)
    {
        tEnd = min(tEnd, innerNear);
    }
    if (tEnd <= tStart)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float3 inscatter = AtmInScatterT(cameraPos, dir, tStart, tEnd, p, transmittance);
    return inscatter;
}

// Glow around the sun seen from inside the atmosphere (plan 240 owner review: a low sun read as a bare disc). The sun's
// light reaches the camera through the full sun-path extinction, so the halo is white and wide with the sun high, and
// smaller, dimmer and orange near the horizon; it vanishes when the planet hides the sun. Two lobes: a tight core that
// covers the disc and a wider soft glow. Zero from outside the atmosphere.
float3 AtmSunHalo(float3 dir, AtmosphereParams p, float intensity, float sharpness)
{
    if (dot(p.cameraPos, p.cameraPos) >= p.outerR * p.outerR)
    {
        return float3(0.0, 0.0, 0.0);
    }
    float s0, s1;
    if (AtmRaySphere(p.cameraPos, p.sunDir, p.innerR, s0, s1) && s1 > 0.0)
    {
        return float3(0.0, 0.0, 0.0);
    }
    float3 extinction = p.invWavelength4 * p.kr4PI + p.km4PI + float3(0.0, p.absorptionG, 0.0);
    float3 sunlight = exp(-AtmSunDepth(p.cameraPos, p) * extinction);
    float c = saturate(dot(dir, p.sunDir));
    float lobes = pow(c, sharpness) + 0.15 * pow(c, sharpness * 0.05);
    return sunlight * (intensity * lobes);
}

#endif // PERIAPSIS_ATMOSPHERE_SCATTER_INCLUDED
