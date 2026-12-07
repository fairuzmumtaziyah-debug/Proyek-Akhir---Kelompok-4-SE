Shader "UPNVJ/GentengMerah"
{
    Properties
    {
        _Color ("Warna Genteng", Color) = (0.753, 0.224, 0.169, 1)
        _TileSize ("Ukuran Genteng (meter)", Vector) = (0.55, 0.32, 0, 0)
        _Joint ("Ketebalan Celah", Range(0.01, 0.1)) = 0.035
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        fixed4 _Color;
        float4 _TileSize;
        half _Joint;
        struct Input { float3 worldPos; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float2 p = IN.worldPos.xz / max(_TileSize.xy, 0.01);
            float row = floor(p.y);
            p.x += fmod(abs(row), 2.0) * 0.5;
            float2 f = frac(p);
            float2 edge = min(f, 1.0 - f);
            float2 aa = max(fwidth(p), 0.001);
            float2 seams = 1.0 - smoothstep(_Joint, _Joint + aa, edge);
            float seam = max(seams.x, seams.y);
            float variation = frac(sin(dot(floor(p), float2(127.1, 311.7))) * 43758.5453);
            half brightness = lerp(0.90, 1.05, variation);
            brightness *= lerp(1.0, 0.72, saturate(seam));
            o.Albedo = _Color.rgb * brightness;
            o.Metallic = 0;
            o.Smoothness = 0.08;
            o.Alpha = _Color.a;
        }
        ENDCG
    }
    FallBack "Diffuse"
}

