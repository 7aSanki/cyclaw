// Stylised gradient sky with soft cartoon clouds, sun / moon disc and night stars.
Shader "Cyclaw/Sky"
{
    Properties
    {
        _TopColor ("Top", Color) = (0.16,0.45,0.90,1)
        _MidColor ("Middle", Color) = (0.45,0.74,0.97,1)
        _HorizonColor ("Horizon", Color) = (0.86,0.95,1,1)
        _GroundColor ("Ground", Color) = (0.62,0.66,0.66,1)
        _CloudColor ("Cloud lit", Color) = (1,1,1,1)
        _CloudShade ("Cloud shade", Color) = (0.72,0.83,0.95,1)
        _CloudCover ("Cloud cover", Range(0,1)) = 0.5
        _SunColor ("Sun / moon", Color) = (1,0.95,0.8,1)
        _SunSize ("Sun size", Range(0.0005,0.02)) = 0.0016
        _Stars ("Stars", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor, _MidColor, _HorizonColor, _GroundColor, _CloudColor, _CloudShade, _SunColor;
                float _CloudCover, _SunSize, _Stars;
            CBUFFER_END
            struct A { float4 p : POSITION; };
            struct V { float4 p : SV_POSITION; float3 d : TEXCOORD0; };
            V vert (A i) { V o; o.p = TransformObjectToHClip(i.p.xyz); o.d = i.p.xyz; return o; }

            float h21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(h21(i), h21(i + float2(1,0)), f.x), lerp(h21(i + float2(0,1)), h21(i + 1), f.x), f.y);
            }
            float fbm(float2 p) { float a = 0.5, s = 0; for (int k = 0; k < 4; k++) { s += a * vnoise(p); p = p * 2.13 + 17.1; a *= 0.5; } return s; }

            half4 frag (V i) : SV_Target
            {
                float3 d = normalize(i.d);
                float y = d.y;
                half3 c = lerp(_HorizonColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.22, y));
                c = lerp(c, _TopColor.rgb, smoothstep(0.15, 0.75, y));
                Light l = GetMainLight();
                float sd = dot(d, l.direction);
                c += _SunColor.rgb * pow(saturate(sd), 24) * 0.22;
                c = lerp(c, _SunColor.rgb * 1.6, smoothstep(1 - _SunSize, 1 - _SunSize * 0.75, sd));
                if (_Stars > 0.01 && y > 0.02)
                {
                    float2 sp = d.xz / (y + 0.35) * 60;
                    float s = h21(floor(sp));
                    float2 f = frac(sp) - 0.5;
                    c += step(0.972, s) * smoothstep(0.22, 0.02, length(f)) * _Stars * (0.5 + 0.5 * sin(_Time.y * 2 + s * 900));
                }
                if (y > 0.01)
                {
                    float2 uv = d.xz / (y + 0.16) * 1.15 + _Time.y * 0.004;
                    float n = fbm(uv);
                    float cover = lerp(0.72, 0.36, _CloudCover);
                    float m = smoothstep(cover, cover + 0.07, n) * smoothstep(0.02, 0.16, y);
                    float lit = smoothstep(-0.10, 0.12, fbm(uv + l.direction.xz * 0.12) - n + 0.02);
                    c = lerp(c, lerp(_CloudColor.rgb, _CloudShade.rgb, lit), m * 0.94);
                }
                c = lerp(c, _GroundColor.rgb, smoothstep(0.0, -0.06, y));
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
