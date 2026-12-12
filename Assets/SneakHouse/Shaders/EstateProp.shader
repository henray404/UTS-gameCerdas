Shader "SneakHouse/EstateProp"
{
    Properties
    {
        _MainTex ("Base color", 2D) = "white" {}
        _BumpMap ("Tangent normal", 2D) = "bump" {}
        _Mask ("Ambient occlusion / roughness / metallic", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _NormalScale ("Normal strength", Range(0,2)) = 1
        _Smoothness ("Smoothness", Range(0,1)) = .3
        _Packed ("Use packed channels", Range(0,1)) = 0
        _EmissionMap ("Bulb emission", 2D) = "black" {}
        [HDR] _EmissionColor ("Emission tint", Color) = (0,0,0,0)
        _PaintedGlow ("Painted prop fill", Range(0,1)) = 0
        _WeatherScale ("Weathering scale", Float) = 1
        _WeatherStrength ("Weathering strength", Range(0,1)) = .45
        _FaceMetal ("Unpacked metal", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 250
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        #pragma multi_compile_local _ ESTATE_PAINTED ESTATE_PROJECTED
        sampler2D _MainTex, _BumpMap, _Mask, _EmissionMap;
        fixed4 _Color;
        #include "UnityStandardUtils.cginc"
        half _NormalScale, _Smoothness, _Packed, _PaintedGlow, _WeatherScale, _WeatherStrength, _FaceMetal;
        half3 _EmissionColor;
        struct Input
        {
            float2 uv_MainTex;
            float4 color : COLOR;
            float3 worldPos;
            float3 worldNormal;
            INTERNAL_DATA
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            o.Occlusion = 1;
            #if defined(ESTATE_PAINTED)
                o.Albedo = IN.color.rgb;
                o.Metallic = IN.color.a;
                o.Smoothness = lerp(.26, .52, IN.color.a);
                o.Emission = IN.color.rgb * _PaintedGlow;
            #elif defined(ESTATE_PROJECTED)
                // Authored garden meshes use flat colours. Project grime and grain with one sample.
                float3 n = abs(WorldNormalVector(IN, float3(0,0,1)));
                float3 p = IN.worldPos * _WeatherScale;
                float2 uv = n.y > max(n.x, n.z) ? p.xz : (n.x > n.z ? p.zy : p.xy);
                fixed3 weather = tex2D(_MainTex, uv).rgb;
                o.Albedo = lerp(fixed3(1,1,1), weather, _WeatherStrength) * _Color.rgb;
                o.Smoothness = _Smoothness;
                o.Metallic = _FaceMetal;
            #else
                float2 uv = IN.uv_MainTex;
                o.Albedo = tex2D(_MainTex, uv).rgb * _Color.rgb;
                o.Normal = UnpackScaleNormal(tex2D(_BumpMap, uv), _NormalScale);
                o.Smoothness = _Smoothness;
                if (_Packed > 0)
                {
                    fixed3 packed = tex2D(_Mask, uv).rgb;
                    o.Occlusion = lerp(1, packed.r, _Packed);
                    o.Smoothness = lerp(_Smoothness, 1 - packed.g, _Packed);
                    o.Metallic = packed.b * _Packed;
                }
                if (any(_EmissionColor > 0))
                    o.Emission = tex2D(_EmissionMap, uv).rgb * _EmissionColor;
            #endif
        }
        ENDCG
    }
    FallBack "Standard"
}
