// Glowing see-through cylinder of the destination: bright at the ground, gone at the top.
Shader "Cyclaw/Marker"
{
    Properties { [HDR] _Color ("Color", Color) = (1, 0.7, 0.1, 1) _Flat ("Ground disc", Float) = 0 }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Color; float _Flat;
            CBUFFER_END
            struct A { float4 p : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 p : SV_POSITION; float2 uv : TEXCOORD0; };
            V vert(A v) { V o; o.p = TransformObjectToHClip(v.p.xyz); o.uv = v.uv; return o; }
            half4 frag(V i) : SV_Target
            {
                half a;
                if (_Flat > 0.5)
                {
                    float r = length(i.uv * 2 - 1);                       // filled softly, with a clear rim and a ring running outwards
                    float edge = max(fwidth(r), 0.002);
                    half inside = 1 - smoothstep(1 - edge * 2, 1, r);
                    half rim = smoothstep(0.86, 0.90, r);
                    half wave = saturate(1 - abs(r - frac(_Time.y * 0.55) * 0.9) * 14) * (1 - frac(_Time.y * 0.55));
                    a = inside * (0.16 + rim * 0.75 + wave * 0.45);
                }
                else
                {
                    float y = i.uv.y;
                    half stripes = 0.86 + 0.14 * sin((y * 5 - _Time.y * 0.7) * 6.2832);
                    a = pow(saturate(1 - y), 1.5) * 0.62 * stripes + (1 - smoothstep(0, 0.035, y)) * 0.35;
                }
                return half4(_Color.rgb, saturate(a) * _Color.a);
            }
            ENDHLSL
        }
    }
}
