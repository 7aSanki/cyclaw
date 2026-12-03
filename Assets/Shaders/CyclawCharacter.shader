// Characters: one mesh, one material. Vertex colour R holds the part slot, _Slots[] its colour (a = gloss).
// Soft two-tone light, warm skin falloff, rim light, baked occlusion (G), drawn face (B) and a thin tinted outline.
Shader "Cyclaw/Character"
{
    Properties
    {
        _FaceTex ("Face sheet 2x2", 2D) = "black" {}
        _Outline ("Outline width (m)", Range(0,0.01)) = 0.0035
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _FaceTex_ST; float _Outline;
        CBUFFER_END
        float4 _Slots[16];
        float4 _Face;      // xy = cell of the face sheet, z = outline on/off
        struct A { float4 p : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; float4 c : COLOR; };
        ENDHLSL

        Pass
        {
            Name "Forward" Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_FaceTex); SAMPLER(sampler_FaceTex);
            struct V { float4 p : SV_POSITION; float3 ws : TEXCOORD0; half3 n : TEXCOORD1; float2 uv : TEXCOORD2; nointerpolation half slot : TEXCOORD3; half2 af : TEXCOORD4; half fog : TEXCOORD5; };
            V vert (A i)
            {
                V o; o.ws = TransformObjectToWorld(i.p.xyz); o.p = TransformWorldToHClip(o.ws); o.n = TransformObjectToWorldNormal(i.n);
                o.uv = i.uv; o.slot = i.c.r; o.af = i.c.gb; o.fog = ComputeFogFactor(o.p.z); return o;
            }
            half4 frag (V i) : SV_Target
            {
                half4 s = _Slots[(int)round(i.slot)];
                half3 alb = s.rgb; half gloss = s.a, skin = i.slot < 0.5 ? 1 : 0;
                half3 n = normalize(i.n); half3 v = GetWorldSpaceNormalizeViewDir(i.ws);
                if (skin > 0.5 && i.af.y > 0.02)
                {
                    float2 q = saturate(i.uv);
                    half4 f = SAMPLE_TEXTURE2D_GRAD(_FaceTex, sampler_FaceTex, (q * 0.996 + 0.002 + float2(_Face.x, 1 - _Face.y)) * 0.5, ddx(i.uv) * 0.5, ddy(i.uv) * 0.5);
                    alb = lerp(alb, f.rgb, f.a * smoothstep(0.1, 0.5, i.af.y));
                }
                half ao = i.af.x;
                Light l = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half ndl = dot(n, l.direction);
                half sh = l.shadowAttenuation;
                half lit = smoothstep(-0.10, 0.30, ndl) * smoothstep(0.15, 0.75, sh);
                // soft terminator picks up the material's own warm tone, strongest on skin
                half edge = saturate(1 - abs(lit - 0.45) * 2.2);
                half3 warm = lerp(alb * half3(1.02, 0.94, 0.92), alb * half3(1.12, 0.74, 0.62), skin);
                half3 base = lerp(alb, warm, edge * 0.55);
                half3 amb = SampleSH(n) * 0.55 + SampleSH(half3(0, 1, 0)) * 0.42;
                half occ = lerp(0.42, 1, ao);
                half3 col = base * (l.color * lit * lerp(0.75, 1, ao) * 0.66 + amb * occ * lerp(half3(1,1,1), half3(1.22, 1.04, 0.94), skin));
                half3 h = normalize(l.direction + v); half sp = pow(saturate(dot(n, h)), lerp(18, 120, gloss));
                col += l.color * lit * smoothstep(0.35, 0.65, sp) * gloss * 0.30;
                half rim = pow(1 - saturate(dot(n, v)), 3.2);
                col += (amb * 0.55 + l.color * 0.20 * saturate(ndl + 0.5) * sh) * smoothstep(0.30, 0.75, rim) * 0.55 * ao * lerp(0.6, 1, saturate(n.y + 0.6));
                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.ws; inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.p);
                uint cnt = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(cnt)
                    Light a = GetAdditionalLight(lightIndex, i.ws);
                    col += alb * min(a.color * a.distanceAttenuation, 1.1) * smoothstep(-0.15, 0.45, dot(n, a.direction)) * 0.7 * occ;
                LIGHT_LOOP_END
                #endif
                return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Outline" Tags { "LightMode"="SRPDefaultUnlit" } Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct V { float4 p : SV_POSITION; nointerpolation half slot : TEXCOORD0; half fog : TEXCOORD1; };
            V vert (A i)
            {
                V o; float3 ws = TransformObjectToWorld(i.p.xyz); float d = distance(ws, _WorldSpaceCameraPos);
                ws += TransformObjectToWorldNormal(i.n) * _Outline * clamp(d * 0.30, 0.35, 2.2) * _Face.z;
                o.p = TransformWorldToHClip(ws); o.slot = i.c.r; o.fog = ComputeFogFactor(o.p.z); return o;
            }
            half4 frag (V i) : SV_Target
            {
                half3 c = _Slots[(int)round(i.slot)].rgb; c = c * c * 0.30 + 0.012;
                return half4(MixFog(c * (SampleSH(half3(0,1,0)) + GetMainLight().color * 0.35), i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster" Tags { "LightMode"="ShadowCaster" } ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 vert (A i) : SV_POSITION { return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(i.p.xyz), TransformObjectToWorldNormal(i.n), _LightDirection))); }
            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags { "LightMode"="DepthOnly" } ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert (A i) : SV_POSITION { return TransformObjectToHClip(i.p.xyz); }
            half4 frag (float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals" Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct V { float4 p : SV_POSITION; half3 n : TEXCOORD0; };
            V vert (A i) { V o; o.p = TransformObjectToHClip(i.p.xyz); o.n = TransformObjectToWorldNormal(i.n); return o; }
            half4 frag (V i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
