#ifndef OPENSQUARE_TUNNEL_LIGHT_INCLUDED
#define OPENSQUARE_TUNNEL_LIGHT_INCLUDED

// How light it is in a tunnel (#1679): the same figures as TunnelLight in Core/Underground/TunnelInsides.cs.
#define OS_TUNNEL_FADE 18.0
#define OS_TUNNEL_LAMPS 0.42
#define OS_TUNNEL_DARK 0.015
#define OS_TUNNEL_LAMPS_FROM 8.0

// metres: to the nearest daylight; lit: 1 where the lamps burn.
half OsTunnelDaylight(float metres)
{
    return (half)exp(-max(metres, 0.0) / OS_TUNNEL_FADE);
}

half OsTunnelLamps(float metres, float lit)
{
    return (half)max(OS_TUNNEL_DARK, OS_TUNNEL_LAMPS * lit * saturate(metres / OS_TUNNEL_LAMPS_FROM));
}

// The share of the lamps' level that is there whatever the way to a lamp (light thrown back by the lining), how much
// the light straight from the lamps adds, and from how far the pools are no longer told apart, metres.
#define OS_TUNNEL_POOL_BASE 0.35
#define OS_TUNNEL_POOL_GAIN 0.65
#define OS_TUNNEL_POOLS_TO 320.0

// The light straight from the lamps on a surface: 1 right under a lamp at the running surface, less between them.
// along: metres along the bore; the lamps hang midway between multiples of spacing. at, lamp: places in the bore's
// cross-section, x to the right and y over the running surface; lamp.x below 0 is two rows, one as far to each side
// (TunnelInsides.LampPlace). n: the surface's normal in the cross-section.
half OsTunnelPools(float along, float spacing, float2 at, float2 lamp, float2 n)
{
    float nearest = (floor(along / spacing) + 0.5) * spacing;
    float reach = max(lamp.y * lamp.y, 4.0);
    half sum = 0.0;
    for (int row = 0; row < 2; row++)
    {
        if (row == 1 && lamp.x >= 0.0) break;
        float x = row == 0 ? lamp.x : -lamp.x;
        for (int k = -1; k <= 1; k++)
        {
            float3 v = float3(x - at.x, lamp.y - at.y, nearest + k * spacing - along);
            float d2 = max(dot(v, v), 0.3);
            float3 l = v * rsqrt(d2);
            // A lamp shines down and to the sides, little upwards; right by it the lining it is fixed to glows.
            sum += saturate(0.3 + 0.7 * l.y) * saturate(n.x * l.x + n.y * l.y) * reach / d2 + 1.1 * exp(-d2 * 0.9);
        }
    }

    return (half)min(sum, 2.2);
}

// The lamps' level with their pools: level as OsTunnelLamps gives it, away the metres from the camera to the surface.
half OsTunnelPooled(half level, half pools, float away)
{
    half near = (half)saturate((OS_TUNNEL_POOLS_TO - away) / (0.5 * OS_TUNNEL_POOLS_TO));
    return level * lerp(1.0, OS_TUNNEL_POOL_BASE + OS_TUNNEL_POOL_GAIN * pools, near);
}

#endif
