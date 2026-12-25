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

#endif
