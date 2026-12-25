// Darkens what stands in a tunnel (#1679): road, tracks, vehicles, wires, which are drawn with the light of the open
// sky. Each straight piece of bore is a block with its figures in its vertices (TunnelInsides.Dark), drawn from the
// inside faces whatever is in front, as the lamps' pools are (LampPool.shader): the pixels whose surface the scene depth
// puts in the bore are multiplied by the light there over the light outside. So nothing else need know of tunnels, and
// lamps and headlight glows, drawn after it, keep shining. Needs the camera's depth texture (SceneDepth.Use).
// Lives under Resources so player builds always include it.
Shader "OpenSquare/TunnelDark"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Dark"
            Tags { "LightMode" = "UniversalForward" }
            // The colour already there times this one; at night a lit tunnel is lighter than the open, so more than 1.
            Blend DstColor Zero
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "TunnelLight.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                // The two ends on the running surface, w metres to the daylight there.
                float4 a : TEXCOORD0;
                float4 b : TEXCOORD1;
                // The level directions square to the planes it ends at: xy at a, zw at b.
                float4 planes : TEXCOORD2;
                // Half width at a, floor, roof, how bright the lamps are (0 dark, 1 a road tunnel's).
                float4 size : TEXCOORD3;
                // x: half width at b.
                float2 more : TEXCOORD4;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                nointerpolation float4 a : TEXCOORD0;
                nointerpolation float4 b : TEXCOORD1;
                nointerpolation float4 planes : TEXCOORD2;
                nointerpolation float4 size : TEXCOORD3;
                nointerpolation float2 more : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformWorldToHClip(TransformObjectToWorld(input.positionOS.xyz));
                output.a = input.a;
                output.b = input.b;
                output.planes = input.planes;
                output.size = input.size;
                output.more = input.more;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.positionCS.xy / _ScaledScreenParams.xy;
                float depth = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
                #endif
                float3 surface = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);

                float2 fromA = surface.xz - input.a.xz;
                float2 fromB = surface.xz - input.b.xz;
                clip(dot(fromA, input.planes.xy));
                clip(-dot(fromB, input.planes.zw) - 1e-5);

                float2 run = input.b.xz - input.a.xz;
                float runLength = max(length(run), 0.01);
                float2 way = run / runLength;
                float t = saturate(dot(fromA, way) / runLength);
                clip(lerp(input.size.x, input.more.x, t) - abs(fromA.x * way.y - fromA.y * way.x));
                float up = surface.y - lerp(input.a.y, input.b.y, t);
                clip(up - input.size.y);
                clip(input.size.z - up);

                float metres = lerp(input.a.w, input.b.w, t);
                half outside = max(Luminance(SampleSH(half3(0.0, 1.0, 0.0))), 0.004);
                half inside = max(outside * OsTunnelDaylight(metres), OsTunnelLamps(metres, input.size.w));
                half factor = clamp(inside / outside, 0.01, 8.0);
                return half4(factor, factor, factor, 1.0);
            }
            ENDHLSL
        }
    }
}
