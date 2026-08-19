#ifndef PERIAPSIS_PATCH_CLIP_INCLUDED
#define PERIAPSIS_PATCH_CLIP_INCLUDED

// Square hole matching SurfacePatch (east/north half-extent), not a cone.
// _PatchClipHalf is halfExtentMetres / bodyRadius (radians at the equator).
// <= 0 disables. _PatchClipDir is the patch centre in Y-up object space.
float _PatchClipHalf;
float3 _PatchClipDir;

void ApplyPatchSquareClip(float3 objPos)
{
    if (_PatchClipHalf <= 0.0)
        return;

    float3 d = normalize(objPos);
    float3 c = _PatchClipDir;
    float c2 = dot(c, c);
    if (c2 < 1e-8)
        return;
    c *= rsqrt(c2);

    float lat = asin(clamp(d.y, -1.0, 1.0));
    float lon = atan2(d.x, d.z);
    float clat = asin(clamp(c.y, -1.0, 1.0));
    float clon = atan2(c.x, c.z);

    float dLat = lat - clat;
    float dLon = lon - clon;
    dLon = atan2(sin(dLon), cos(dLon));

    float cosC = cos(clat);
    if (abs(cosC) < 1e-4)
        cosC = cosC < 0.0 ? -1e-4 : 1e-4;
    float east = dLon * cosC;

    if (abs(east) < _PatchClipHalf && abs(dLat) < _PatchClipHalf)
        discard;
}

#endif
