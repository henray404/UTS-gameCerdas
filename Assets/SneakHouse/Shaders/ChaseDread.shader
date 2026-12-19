Shader "Hidden/SneakHouse/ChaseDread"
{
    Properties { _MainTex ("Scene", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Glow;
            float4 _MainTex_TexelSize;
            #pragma target 3.0
            float _Intensity, _Pulse, _Clock, _Surge;
            float4 _Grade, _Tell;

            float bayer2(float2 p)
            {
                float2 b = fmod(p, 2);
                return 2 * abs(b.x - b.y) + b.y;
            }

            fixed4 frag(v2f_img input) : SV_Target
            {
                float2 uv = input.uv;
                float2 aspect = float2(_ScreenParams.x / _ScreenParams.y, 1);
                float2 centered = (uv - .5) * aspect;
                float edge = smoothstep(.19, .85, length(centered));
                float gain = _Grade.w;
                float2 delta = (uv - _Tell.zw) * aspect;
                float ripple = 0;
                float strength = gain * _Tell.y;
                if (_Tell.x == 2)
                {
                    float r = length(delta);
                    float wave = (r - .84 * _Tell.y) * 52;
                    float envelope = smoothstep(.02, .13, r) * (1 - smoothstep(4, 11, abs(wave)))
                        * (1 - smoothstep(.76, 1, _Tell.y)) * gain;
                    uv += delta / max(r, .01) / aspect * sin(wave) * envelope * .019;
                    ripple = pow(saturate(cos(wave)), 6) * envelope;
                }
                if (_Tell.x == 5) uv.y += sin(uv.y * 14) * .023 * edge * strength;
                float2 split = centered * _MainTex_TexelSize.xy * edge * min(1.2, 1.2 * _Intensity + _Surge);
                float3 rgb = tex2D(_MainTex, uv).rgb;
                rgb.r = tex2D(_MainTex, uv + split).r;
                rgb.b = tex2D(_MainTex, uv - split).b;
                // Filter bright pixels at quarter resolution before grading in perceptual space.
                float2 d = abs(_MainTex_TexelSize.xy) * 5;
                float3 glow = tex2D(_Glow, uv).rgb * 2;
                glow += tex2D(_Glow, uv + float2(d.x,0)).rgb + tex2D(_Glow, uv - float2(d.x,0)).rgb;
                glow += tex2D(_Glow, uv + float2(0,d.y)).rgb + tex2D(_Glow, uv - float2(0,d.y)).rgb;
                glow += tex2D(_Glow, uv + d).rgb + tex2D(_Glow, uv - d).rgb;
                glow += tex2D(_Glow, uv + float2(d.x,-d.y)).rgb + tex2D(_Glow, uv - float2(d.x,-d.y)).rgb;
                rgb = sqrt(max(0, rgb + glow * (.058 * gain)));
                float luma = dot(rgb, float3(.2126, .7152, .0722));
                float peak = max(rgb.r, max(rgb.g, rgb.b));
                float protect = smoothstep(.02, .14, rgb.g - max(rgb.r,rgb.b));
                float tone = gain * (1 - protect);
                float cold = 1 - smoothstep(.09, .44, luma);
                rgb += tone * (cold * float3(-.065,.012,.145) * luma + cold * float3(.004,.008,.018)
                    + (1 - cold) * float3(.105,.028,-.135) * luma * (1 - smoothstep(.5,.87,peak)));
                rgb = lerp(rgb, luma.xxx, (1 - protect) * min(.22, _Intensity * .15 + _Grade.y * gain));
                float slow = smoothstep(.85, 1, _Grade.z) * (.5 + .5 * sin(_Clock * 3 + sin(_Clock * 1.7)));
                float dark = edge * (_Intensity * (.32 + _Pulse * .04) + gain * (.33 + _Grade.x + .025 * slow));
                rgb *= 1 - min(.62, dark) * (1 - .78 * max(protect, smoothstep(.34,.84,peak)));
                float2 pixel = floor(input.uv * _ScreenParams.xy / max(1, floor(_ScreenParams.y / 540 + .5)));
                float threshold = (4 * bayer2(pixel) + bayer2(floor(pixel / 2)) + .5) / 16;
                float textureWeight = tone * (1 - smoothstep(.32,.78,peak)) * (.65 + .35 * edge);
                float quantized = floor(luma * 19 + threshold) / 19;
                float grain = frac(sin(dot(floor(input.uv * _ScreenParams.xy), float2(12.9898,78.233)) + floor(_Clock * 18)) * 43758.5453);
                rgb += textureWeight * ((quantized - luma) * .78 + (grain - .5) * (.063 + .032 * _Intensity));
                if (_Tell.x == 1)
                {
                    float seam = abs(centered.y) - (.39 - .012 * _Tell.y);
                    rgb = lerp(rgb, float3(.016,.009,.006), smoothstep(-.003,.003,seam) * saturate(gain * 1.22) * .97);
                    rgb += float3(.49,.27,.08) * exp(-abs(seam) * 255) * gain;
                }
                if (_Tell.x == 2) rgb += float3(.24,.37,.42) * ripple;
                if (_Tell.x == 3)
                {
                    float breath = .5 - .5 * cos(_Tell.y * 12.56637);
                    float mist = .27 + .09 * breath + .044 * sin(uv.x * 24 + _Clock) + .026 * sin(uv.x * 57 - _Clock * 2);
                    float fog = (1 - smoothstep(0, mist, uv.y)) * (.43 + .37 * breath + .09 * grain);
                    rgb = lerp(rgb, float3(.72,.76,.81), gain * fog);
                }
                if (_Tell.x == 4)
                {
                    float halo = (1 - smoothstep(.08,.39,length(delta))) * strength;
                    rgb = lerp(rgb, float3(.85,.96,1) - rgb * .67, halo * lerp(.56,.22,smoothstep(.32,.85,peak)));
                }
                if (_Tell.x == 5) rgb += float3(.4,.24,.09) * strength * (1 - smoothstep(0,.32,uv.y));
                rgb = saturate(rgb);
                return fixed4(rgb * rgb, 1);
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment highlights
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            half3 bright(float2 uv)
            {
                half3 c = tex2D(_MainTex, uv).rgb;
                return min(c, 2) * smoothstep(.18,.66,max(c.r,max(c.g,c.b)));
            }
            half4 highlights(v2f_img input) : SV_Target
            {
                float2 d = _MainTex_TexelSize.xy;
                float2 e = float2(d.x,-d.y);
                return half4((bright(input.uv+d) + bright(input.uv-d) + bright(input.uv+e) + bright(input.uv-e)) * .25, 1);
            }
            ENDCG
        }
    }
}
