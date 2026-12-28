#ifndef OPENSQUARE_TUNNEL_HOLES_INCLUDED
#define OPENSQUARE_TUNNEL_HOLES_INCLUDED

// Straight pieces of tunnel bore cut out of the ground, or of a chamber's walls (#1679). The same test as
// HolePiece.Cuts (Core/Underground/TunnelLayouts.cs) and BoreOutline (TunnelBores.cs), set per draw by TunnelHoleValues.
//   A: xyz the start on the running surface, w half the outline's width
//   B: xy the level direction (x, z), z the slope, w the length
//   C: x where the roof's arch springs, y its rise, z where the floor's sag starts, w its depth, over the running surface
//   D: x nothing lower than this over the running surface is cut (TunnelEntrances.CutFrom)
#define OS_HOLES_MAX 16
float4 _OsHoleA[OS_HOLES_MAX];
float4 _OsHoleB[OS_HOLES_MAX];
float4 _OsHoleC[OS_HOLES_MAX];
float4 _OsHoleD[OS_HOLES_MAX];
float _OsHoleCount;

bool OsInHole(float3 p)
{
    int count = (int)min(_OsHoleCount + 0.5, (float)OS_HOLES_MAX);
    bool cut = false;
    for (int i = 0; i < count; i++)
    {
        float2 d = p.xz - _OsHoleA[i].xz;
        float2 way = _OsHoleB[i].xy;
        float along = dot(d, way);
        float u = (d.x * way.y - d.y * way.x) / max(_OsHoleA[i].w, 0.01);
        float up = p.y - _OsHoleA[i].y - along * _OsHoleB[i].z;
        float arc = sqrt(saturate(1.0 - u * u));
        cut = cut || (along >= 0.0 && along <= _OsHoleB[i].w && abs(u) <= 1.0
            && up <= _OsHoleC[i].x + _OsHoleC[i].y * arc && up >= max(_OsHoleD[i].x, _OsHoleC[i].z - _OsHoleC[i].w * arc));
    }

    return cut;
}

void OsClipHoles(float3 positionWS)
{
    clip(OsInHole(positionWS) ? -1.0 : 1.0);
}

#endif
