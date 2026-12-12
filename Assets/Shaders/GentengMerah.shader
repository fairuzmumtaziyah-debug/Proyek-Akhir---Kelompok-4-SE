Shader "UPNVJ/GentengMerah"
{
    Properties
    {
        _Color ("Warna Genteng", Color) = (0.753, 0.224, 0.169, 1)
        _TileSize ("Lebar dan jarak baris (meter)", Vector) = (0.31, 0.37, 0, 0)
        _Joint ("Lebar bayangan sambungan", Range(0.01, 0.1)) = 0.035
        _Relief ("Relief genteng", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0

        fixed4 _Color;
        float4 _TileSize;
        half _Joint;
        half _Relief;

        struct Input
        {
            float3 roof;
        };

        void vert(inout appdata_full vertex, out Input output)
        {
            UNITY_INITIALIZE_OUTPUT(Input, output);

            // Align the channels with the fall of each facet, including rotated roof meshes.
            float3 normal = UnityObjectToWorldNormal(vertex.normal);
            float2 fall = normal.xz;
            if (dot(fall, fall) < 0.0001)
                fall = float2(0, 1);

            float3 across = normalize(float3(fall.y, 0, -fall.x));
            float3 uphill = normalize(cross(normal, across));
            float3 world = mul(unity_ObjectToWorld, vertex.vertex).xyz;

            vertex.tangent.xyz = normalize(mul((float3x3)unity_WorldToObject, across));
            vertex.tangent.w = unity_WorldTransformParams.w;
            output.roof = float3(dot(world, across), dot(world, uphill), normal.y);
        }

        void surf(Input input, inout SurfaceOutputStandard output)
        {
            float2 size = max(_TileSize.xy, 0.01);
            float2 tile = input.roof.xy / size;
            float2 footprint = fwidth(tile);
            float detail = (1.0 - smoothstep(0.25, 0.72, max(footprint.x, footprint.y)))
                         * smoothstep(0.36, 0.62, input.roof.z) * _Relief;

            // A rounded crown drains into a wide pan. Aligned courses overlap downhill.
            float waveSin, waveCos;
            sincos(6.2831853 * (tile.x - 0.30), waveSin, waveCos);
            float barrel = 0.5 + 0.5 * waveCos;
            float crown = barrel * barrel;
            float crownSlope = -6.2831853 * barrel * waveSin;
            float course = tile.y + 0.13 * crown;
            float along = frac(course);

            float roundedToe = 1.0 - smoothstep(0.0, 0.13, along);
            float hiddenHead = smoothstep(0.79, 1.0, along);
            float rise = -0.014 + (0.056 + 0.032 * crown) * roundedToe - 0.029 * hiddenHead;
            float roll = (0.048 - 0.012 * along + 0.13 * rise) * crownSlope;
            output.Normal = normalize(float3(-float2(roll, rise) / size * detail, 1.0));

            // Contact shadow under the exposed toe follows its curved edge.
            float joint = _Joint * lerp(1.0, 1.8, crown);
            float edge = frac(course + 0.5) - 0.5;
            float filter = clamp(fwidth(course) * 0.65, 0.006, 0.14);
            float overlap = smoothstep(-joint - filter, -joint + filter, edge)
                          * (1.0 - smoothstep(-filter, filter, edge));
            float2 cell = floor(float2(tile.x + 0.20, course));
            float clay = frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
            float tone = lerp(0.95, 1.05, clay) * lerp(0.89, 1.08, crown);
            tone *= (1.0 + 0.06 * roundedToe) * (1.0 - 0.41 * overlap);
            output.Albedo = _Color.rgb * lerp(1.0, tone, detail);
            output.Metallic = 0;
            output.Smoothness = 0.12;
            output.Alpha = _Color.a;
        }
        ENDCG
    }

    FallBack "Diffuse"
}
