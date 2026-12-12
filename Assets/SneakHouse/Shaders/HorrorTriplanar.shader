// World-space PBR for scaled geometry without authored UVs.
Shader "SneakHouse/HorrorTriplanar"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo", 2D) = "white" {}
        _BumpMap ("Tangent normal", 2D) = "bump" {}
        _Mask ("Ambient occlusion / roughness / metal", 2D) = "white" {}
        _NormalStrength ("Normal strength", Range(0, 2)) = 0
        _Packed ("Use packed channels", Range(0, 1)) = 0
        _Tiling ("Metres per tile", Float) = 2
        _Glossiness ("Smoothness", Range(0, 1)) = .12
        _Grime ("Grime", Range(0, 1)) = .55
        _StoreyHeight ("Storey height", Float) = 3
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        #include "UnityStandardUtils.cginc"
        sampler2D _MainTex, _BumpMap, _Mask;
        fixed4 _Color;
        half _Tiling, _Glossiness, _Grime, _StoreyHeight, _NormalStrength, _Packed;
        struct Input { float3 worldPos; float3 worldNormal; INTERNAL_DATA };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            // Architectural meshes are flat panels. Project onto their dominant face, once per map.
            half3 axis = abs(WorldNormalVector(IN, float3(0, 0, 1)));
            bool side = axis.x >= max(axis.y, axis.z);
            bool horizontal = axis.y >= axis.z;
            float3 p = IN.worldPos / max(.05, _Tiling);
            float2 uv = side ? p.zy : horizontal ? p.xz : p.xy;
            fixed3 albedo = tex2D(_MainTex, uv).rgb;
            half storey = frac(IN.worldPos.y / max(.5, _StoreyHeight));
            half soot = 1 - smoothstep(0, .28, storey);
            o.Albedo = albedo * _Color.rgb * (1 - _Grime * .43 * soot);
            o.Smoothness = _Glossiness * (1 - .4 * soot);
            if (_Packed > 0)
            {
                fixed3 mask = tex2D(_Mask, uv).rgb;
                o.Smoothness = lerp(o.Smoothness, 1 - mask.g, _Packed);
                o.Occlusion = lerp(1, mask.r, _Packed);
                o.Metallic = mask.b * _Packed;
            }
            if (_NormalStrength > 0)
            {
                half2 n = UnpackScaleNormal(tex2D(_BumpMap, uv), _NormalStrength).xy;
                half3 perturb = side ? half3(0, n.y, n.x) : horizontal ? half3(n.x, 0, n.y) : half3(n.x, n.y, 0);
                half3 tangent = WorldNormalVector(IN, float3(1, 0, 0));
                half3 bitangent = WorldNormalVector(IN, float3(0, 1, 0));
                o.Normal = normalize(half3(dot(perturb, tangent), dot(perturb, bitangent), 1));
            }
        }
        ENDCG
    }
    FallBack "Diffuse"
}
