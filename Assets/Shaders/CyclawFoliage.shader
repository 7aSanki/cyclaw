// Soft, wrapped-lit foliage with vertex-colour gradient and wind sway. Forward+, shadows and SSAO aware.
Shader "Cyclaw/Foliage"
{
    Properties
    {
        _TopColor ("Lit top", Color) = (0.62,0.86,0.30,1)
        _BottomColor ("Shaded bottom", Color) = (0.13,0.42,0.22,1)
        _Wind ("Wind strength", Range(0,0.5)) = 0.10
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _TopColor, _BottomColor; float _Wind;
        CBUFFER_END
        float3 Sway(float3 ws, half h)
        {
            float t = _Time.y;
            float3 o = float3(sin(t * 1.3 + ws.x * 0.35 + ws.z * 0.2), 0.35 * sin(t * 2.1 + ws.z * 0.8 + ws.x), cos(t * 1.1 + ws.z * 0.3));
            return ws + o * _Wind * h;
        }
        ENDHLSL
        Pass
        {
            Name "ForwardLit" Tags { "LightMode"="UniversalForward" }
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
            struct A { float4 p : POSITION; float3 n : NORMAL; half4 c : COLOR; };
            struct V { float4 p : SV_POSITION; float3 ws : TEXCOORD0; half3 n : TEXCOORD1; half4 c : COLOR; half fog : TEXCOORD2; };
            V vert (A i)
            {
                V o; o.ws = Sway(TransformObjectToWorld(i.p.xyz), i.c.a); o.p = TransformWorldToHClip(o.ws);
                o.n = TransformObjectToWorldNormal(i.n); o.c = i.c; o.fog = ComputeFogFactor(o.p.z); return o;
            }
            half4 frag (V i) : SV_Target
            {
                half3 n = normalize(i.n);
                Light l = GetMainLight(TransformWorldToShadowCoord(i.ws));
                half wrap = saturate((dot(n, l.direction) + 0.45) / 1.45);
                half sh = lerp(0.42, 1, l.shadowAttenuation);
                half band = smoothstep(0.12, 0.85, wrap * sh);
                half3 alb = lerp(_BottomColor.rgb, _TopColor.rgb, saturate(band * 0.7 + i.c.g * 0.45 - 0.1)) * lerp(0.9, 1.1, i.c.r);
                half3 col = alb * (l.color * (0.25 + 0.65 * band) + SampleSH(n) * 0.75);
                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.ws; inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.p);
                uint cnt = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(cnt)
                    Light a = GetAdditionalLight(lightIndex, i.ws);
                    col += alb * min(a.color * a.distanceAttenuation, 0.55) * saturate(dot(n, a.direction) * 0.6 + 0.4);
                LIGHT_LOOP_END
                #endif
                return half4(MixFog(col, i.fog), 1);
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
            struct A { float4 p : POSITION; float3 n : NORMAL; half4 c : COLOR; };
            float4 vert (A i) : SV_POSITION
            {
                float3 ws = Sway(TransformObjectToWorld(i.p.xyz), i.c.a);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(ws, TransformObjectToWorldNormal(i.n), _LightDirection)));
            }
            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals" Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct A { float4 p : POSITION; float3 n : NORMAL; half4 c : COLOR; };
            struct V { float4 p : SV_POSITION; half3 n : TEXCOORD0; };
            V vert (A i) { V o; o.p = TransformWorldToHClip(Sway(TransformObjectToWorld(i.p.xyz), i.c.a)); o.n = TransformObjectToWorldNormal(i.n); return o; }
            half4 frag (V i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags { "LightMode"="DepthOnly" } ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct A { float4 p : POSITION; half4 c : COLOR; };
            float4 vert (A i) : SV_POSITION { return TransformWorldToHClip(Sway(TransformObjectToWorld(i.p.xyz), i.c.a)); }
            half4 frag (float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }
    }
}
