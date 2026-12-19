Shader "Hidden/SneakHouse/GlareEcho"
{
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float3 _Offset;
            float4 vert(float4 vertex : POSITION) : SV_POSITION
            {
                return UnityWorldToClipPos(mul(unity_ObjectToWorld, vertex).xyz + _Offset);
            }
            fixed4 frag(float4 position : SV_POSITION) : SV_Target
            {
                clip(.68 - frac(dot(floor(position.xy), float2(.75488, .56984))));
                return fixed4(.58, .86, 1, 1);
            }
            ENDCG
        }
    }
}
