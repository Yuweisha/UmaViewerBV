Shader "Tracen/Procedural"
{
    Properties
    {
        _BaseColor ("BaseColor", Color) = (0.5,0.5,0.5,1)
        _Metallic ("Metallic", Float) = 0
        _Roughness ("Roughness", Float) = 0.5
        _Scale ("Scale", Float) = 10
        _Variation ("Variation", Float) = 0
        _Tooth ("Tooth", Float) = 0
        _Depth ("Depth", Float) = 0.0005
        _Joint ("Joint", Float) = 0
        _Type ("Type", Float) = 0
        _Dir ("Direction", Vector) = (1,0,0,0)

        _PatKind ("PatternKind", Float) = 0
        _PatC1 ("PatC1", Color) = (0.5,0.5,0.5,1)
        _PatC2 ("PatC2", Color) = (0.5,0.5,0.5,1)
        _PatNoiseScale ("PatNoiseScale", Float) = 5
        _PatNoiseDetail ("PatNoiseDetail", Float) = 3
        _PatNoiseRough ("PatNoiseRough", Float) = 0.57
        _PatNoiseOn ("PatNoiseOn", Float) = 1
        _PatFac ("PatFac", Float) = 0.5

        _RampCount ("RampCount", Float) = 0
        _RampPos0 ("RampPos0", Float) = 0
        _RampPos1 ("RampPos1", Float) = 0.5
        _RampPos2 ("RampPos2", Float) = 1
        _RampC0 ("RampC0", Color) = (0.5,0.5,0.5,1)
        _RampC1 ("RampC1", Color) = (0.5,0.5,0.5,1)
        _RampC2 ("RampC2", Color) = (0.5,0.5,0.5,1)

        _BrickScale ("BrickScale", Float) = 1
        _BrickMortarSize ("BrickMortarSize", Float) = 0.01
        _BrickMortarSmooth ("BrickMortarSmooth", Float) = 0.1
        _BrickWidth ("BrickWidth", Float) = 0.5
        _BrickRowHeight ("BrickRowHeight", Float) = 0.25
        _BrickMortarColor ("BrickMortarColor", Color) = (0.3,0.3,0.3,1)

        _PreBumpOn ("PreBumpOn", Float) = 0
        _PreBumpStrength ("PreBumpStrength", Float) = 0.45
        _PreBumpDistance ("PreBumpDistance", Float) = 0.001
        _PreNoiseScale ("PreNoiseScale", Float) = 7
        _PreNoiseDetail ("PreNoiseDetail", Float) = 4
        _PreNoiseRough ("PreNoiseRough", Float) = 0.57

        _EmissionColor ("EmissionColor", Color) = (1,1,1,1)
        _EmissionStrength ("EmissionStrength", Float) = 0
        _BumpMul ("BumpMul", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor, _PatC1, _PatC2, _EmissionColor;
            float4 _RampC0, _RampC1, _RampC2, _BrickMortarColor;
            float4 _Dir;
            float _Metallic,_Roughness,_Scale,_Variation,_Tooth,_Depth,_Joint,_Type;
            float _PatKind,_PatNoiseScale,_PatNoiseDetail,_PatNoiseRough,_PatNoiseOn,_PatFac;
            float _RampCount,_RampPos0,_RampPos1,_RampPos2;
            float _BrickScale,_BrickMortarSize,_BrickMortarSmooth,_BrickWidth,_BrickRowHeight;
            float _PreBumpOn,_PreBumpStrength,_PreBumpDistance,_PreNoiseScale,_PreNoiseDetail,_PreNoiseRough;
            float _EmissionStrength,_BumpMul;
        CBUFFER_END

        struct TracenAttributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; };
        struct TracenVaryings {
            float4 positionCS:SV_POSITION;
            float3 positionWS:TEXCOORD0;
            float3 objPos:TEXCOORD1;
            float3 normalWS:TEXCOORD2;
        };

        TracenVaryings TracenVert(TracenAttributes IN)
        {
            TracenVaryings OUT;
            VertexPositionInputs p = GetVertexPositionInputs(IN.positionOS.xyz);
            OUT.positionCS = p.positionCS;
            OUT.positionWS = p.positionWS;
            OUT.objPos = IN.positionOS.xyz;
            OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
            return OUT;
        }
        ENDHLSL

        // ---------------- Forward ----------------
        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex TracenVert
            #pragma fragment TracenFrag
            #pragma target 4.5
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float hash31(float3 p){
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }
            float3 grad3(float3 i){
                float h1 = hash31(i);
                float h2 = hash31(i + 19.19);
                float3 g = float3(h1, h2, frac(h1*h2*7.13)) * 2.0 - 1.0;
                return normalize(g + 1e-4);
            }
            float perlin3(float3 p){
                float3 i = floor(p);
                float3 f = frac(p);
                float3 u = f*f*(3.0-2.0*f);
                float n000 = dot(grad3(i), f);
                float n100 = dot(grad3(i+float3(1,0,0)), f-float3(1,0,0));
                float n010 = dot(grad3(i+float3(0,1,0)), f-float3(0,1,0));
                float n110 = dot(grad3(i+float3(1,1,0)), f-float3(1,1,0));
                float n001 = dot(grad3(i+float3(0,0,1)), f-float3(0,0,1));
                float n101 = dot(grad3(i+float3(1,0,1)), f-float3(1,0,1));
                float n011 = dot(grad3(i+float3(0,1,1)), f-float3(0,1,1));
                float n111 = dot(grad3(i+float3(1,1,1)), f-float3(1,1,1));
                float nx00 = lerp(n000,n100,u.x);
                float nx10 = lerp(n010,n110,u.x);
                float nx01 = lerp(n001,n101,u.x);
                float nx11 = lerp(n011,n111,u.x);
                float nxy0 = lerp(nx00,nx10,u.y);
                float nxy1 = lerp(nx01,nx11,u.y);
                return lerp(nxy0,nxy1,u.z);
            }
            float fbm3(float3 p, int detail, float rough, float lac){
                float sum = 0.0, amp = 1.0, norm = 0.0, freq = 1.0;
                for(int i=0;i<8;i++){
                    if(i>=detail) break;
                    sum += amp * perlin3(p*freq);
                    norm += amp;
                    amp *= rough;
                    freq *= lac;
                }
                float v = sum / max(norm, 1e-4);
                return saturate(v*0.5 + 0.5);
            }
            float3 evalRamp(float f){
                if(_RampCount < 1.5) return _RampC0.rgb;
                if(_RampCount < 2.5){
                    float t = saturate((f - _RampPos0) / max(_RampPos1 - _RampPos0, 1e-4));
                    return lerp(_RampC0.rgb, _RampC1.rgb, t);
                }
                if(f <= _RampPos1){
                    float t = saturate((f - _RampPos0) / max(_RampPos1 - _RampPos0, 1e-4));
                    return lerp(_RampC0.rgb, _RampC1.rgb, t);
                }
                float t = saturate((f - _RampPos1) / max(_RampPos2 - _RampPos1, 1e-4));
                return lerp(_RampC1.rgb, _RampC2.rgb, t);
            }
            float3 evalBrick(float3 p, float3 nrm, out float jointOut){
                jointOut = 0.0;
                float2 c;
                float an = abs(nrm.x), bn = abs(nrm.y), cn = abs(nrm.z);
                if(cn >= an && cn >= bn) c = p.xy;
                else if(bn >= an) c = float2(p.x, p.z);
                else c = float2(p.y, p.z);
                c *= _BrickScale;
                float row = floor(c.y / _BrickRowHeight);
                float off = fmod(row, 2.0) * 0.5 * _BrickWidth;
                float bx = fmod(c.x + off, _BrickWidth) / _BrickWidth;
                float by = fmod(c.y, _BrickRowHeight) / _BrickRowHeight;
                float dx = min(bx, 1.0-bx) * _BrickWidth;
                float dy = min(by, 1.0-by) * _BrickRowHeight;
                float edge = min(dx, dy);
                float m = smoothstep(_BrickMortarSize, _BrickMortarSize + _BrickMortarSmooth*0.01 + 1e-5, edge);
                float h = frac(sin(dot(float2(floor((c.x + off)/_BrickWidth), row), float2(12.9898,78.233))) * 43758.5453);
                float3 bc = lerp(_PatC1.rgb, _PatC2.rgb, 0.5 + (h - 0.5) * 0.55); // 压低每块板的随机色差，避免像水渍
                jointOut = 1.0 - m;
                return lerp(_BrickMortarColor.rgb, bc, m);
            }
            float3 evalPattern(float3 p, float3 nrm, out float jointOut){
                jointOut = -1.0;
                if(_PatKind < 0.5) return _BaseColor.rgb;
                if(_PatKind < 2.5){
                    // ramp/mix 的因子在 Blender 里是噪声时用噪声；不是噪声（如木地板 ramp 由位移噪声链驱动）就退化为常量因子，避免把整片表面搞成脏斑
                    float pf = _PatFac;
                    if(_PatNoiseOn > 0.5) pf = fbm3(p * _PatNoiseScale, (int)max(_PatNoiseDetail,1.0), _PatNoiseRough, 2.0);
                    if(_PatKind < 1.5) return lerp(_PatC1.rgb, _PatC2.rgb, pf);
                    return evalRamp(pf);
                }
                return evalBrick(p, nrm, jointOut);
            }

            float3 BrdfGGX(float3 N, float3 V, float3 L, float3 albedo, float rough, float metal, float3 lightColor)
            {
                float3 F0 = lerp(float3(0.04,0.04,0.04), albedo, metal);
                float a = max(rough, 0.02);
                float a2 = a*a;
                float NdotL = saturate(dot(N,L));
                float NdotV = saturate(dot(N,V))+1e-5;
                float3 H = normalize(L+V);
                float NdotH = saturate(dot(N,H));
                float VdotH = saturate(dot(V,H));
                float3 F = F0 + (1.0-F0)*pow(1.0-VdotH,5.0);
                float dGGX = a2 / (3.14159 * pow(NdotH*NdotH*(a2-1.0)+1.0, 2.0) + 1e-5);
                float kk = (a+1.0); kk = kk*kk/8.0;
                float gL = NdotL/(NdotL*(1.0-kk)+kk+1e-5);
                float gV = NdotV/(NdotV*(1.0-kk)+kk+1e-5);
                float3 spec = F * dGGX * gL * gV / (4.0*NdotL*NdotV+1e-4);
                float3 diffuse = albedo * (1.0-metal) / 3.14159;
                return (diffuse + spec) * lightColor * NdotL;
            }

            half4 TracenFrag(TracenVaryings IN) : SV_Target
            {
                float3 nW = normalize(IN.normalWS);
                float3 p0 = float3(-IN.objPos.x, IN.objPos.y, IN.objPos.z); // Unity mesh local (-bx,by,bz) -> Blender (bx,by,bz)
                float rnd = frac(sin(dot(TransformObjectToWorld(float3(0,0,0)), float3(12.9898,78.233,37.719))) * 43758.5453);
                float3 p = p0 + rnd;

                float jointOut = -1.0;
                float3 patCol = evalPattern(p0, nW, jointOut);
                float joint = _Joint;
                if(jointOut >= 0.0) joint = jointOut;

                float3 albedo = patCol;
                float rough = _Roughness;
                float height = 0.5;
                float bumpStrength = 0.46;

                if(abs(_Type - 12.0) < 0.5) // Water
                {
                    float t = _Time.y;
                    float3 pw1 = (p0 + t * float3(0.142,-0.054,0.018)) * float3(0.74,1.9,1.0);
                    float3 pw2 = (p0 + t * float3(-0.07,0.125,0.019)) * float3(1.6,0.85,1.0);
                    float wn1 = fbm3(pw1 * 3.7, 3, 0.57, 2.0);
                    float wn2 = fbm3(pw2 * 8.9, 3, 0.57, 2.0);
                    float wm = lerp(wn1, wn2, 0.34);
                    albedo = patCol;
                    rough = wn2 * 0.094 + 0.009;
                    height = wm;
                    bumpStrength = 0.59;
                }
                else if(abs(_Type - 0.0) < 0.5) // FLAT
                {
                    albedo = patCol;
                    height = 0.5;
                    bumpStrength = 0.0;
                }
                else
                {
                    float3 pp = p;
                    float k = 8.1;
                    if(abs(_Type - 8.0) < 0.5){ k = 63.0; pp = p * (1.0 + _Dir.xyz * -0.982); }
                    else if(abs(_Type - 11.0) < 0.5){ k = 3.8; pp = p * (1.0 + _Dir.xyz * -0.864); }
                    else if(abs(_Type - 9.0) < 0.5){ k = 19.0; pp = p * (1.0 + _Dir.xyz * -0.974); }
                    else if(abs(_Type - 2.0) < 0.5){ k = 0.59; }
                    else if(abs(_Type - 3.0) < 0.5){ k = 7.2; }
                    else if(abs(_Type - 4.0) < 0.5){ k = 46.0; }
                    else if(abs(_Type - 5.0) < 0.5){ k = 46.0; }
                    else if(abs(_Type - 6.0) < 0.5){ k = 46.0; }
                    else if(abs(_Type - 7.0) < 0.5){ k = 5.7; }
                    else { k = 8.1; }

                    float n1 = fbm3(pp * _Scale, 2, 0.57, 2.0);
                    float n2 = fbm3(pp * k, 3, 0.57, 2.0);
                    float m = lerp(n2, n1, 0.44);

                    if(abs(_Type - 10.0) < 0.5) // Woven fibre
                    {
                        float w1 = sin(dot(p, float3(1.0,0.036,0.747)) * _Scale * 6.28319);
                        float w2 = sin(dot(p, float3(-0.03,1.0,-0.861)) * _Scale * 6.28319);
                        float w = w1 * w2 * 0.25 + 0.5;
                        m = lerp(n1, w, 0.51);
                        height = m;
                    }
                    else if(abs(_Type - 9.0) < 0.5) // Timber
                    {
                        float ring = 0.5 + 0.48 * sin(dot(pp, float3(0.77,1.0,0.62)) * 384.0 + n2 * 11.89);
                        float mixA = lerp(n2, ring, 0.226);
                        m = lerp(mixA, n1, 0.44);
                        height = n1;
                    }
                    else
                    {
                        height = n1;
                    }

                    float d = m - 0.5;
                    albedo = patCol * (1.0 + d * _Variation);
                    rough = _Roughness - d * _Tooth;
                    if(abs(_Type - 1.0) < 0.5 || abs(_Type - 6.0) < 0.5 || abs(_Type - 7.0) < 0.5)
                        rough += joint * 0.15;
                }

                rough = saturate(rough);
                albedo = saturate(albedo);

                float hTotal = height;
                if(_PreBumpOn > 0.5 && bumpStrength > 0.0)
                {
                    float hp = fbm3(p * _PreNoiseScale, (int)max(_PreNoiseDetail,1.0), _PreNoiseRough, 2.0);
                    float ratio = _PreBumpDistance / max(_Depth, 1e-6);
                    hTotal = height + hp * ratio * (_PreBumpStrength / 0.46) * 0.5;
                }

                float3 dpdx = ddx(IN.positionWS);
                float3 dpdy = ddy(IN.positionWS);
                float dhdx = ddx(hTotal);
                float dhdy = ddy(hTotal);
                float3 r1 = cross(dpdy, nW);
                float3 r2 = cross(nW, dpdx);
                float det = dot(dpdx, r1);
                float3 grad = sign(det) * (dhdx * r1 + dhdy * r2);
                float3 N = normalize(abs(det) * nW - grad * _Depth * bumpStrength * _BumpMul);

                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));

                // main light
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 col = BrdfGGX(N, V, mainLight.direction, albedo, rough, _Metallic,
                                     mainLight.color * mainLight.distanceAttenuation * mainLight.shadowAttenuation);

                #if defined(_ADDITIONAL_LIGHTS)
                uint pixelLightCount = GetAdditionalLightsCount();
                for (uint li = 0u; li < pixelLightCount; ++li)
                {
                    Light light = GetAdditionalLight(li, IN.positionWS);
                    col += BrdfGGX(N, V, light.direction, albedo, rough, _Metallic,
                                   light.color * light.distanceAttenuation * light.shadowAttenuation);
                }
                #endif

                // ambient (SH) + simple env reflection for metals
                float3 amb = SampleSH(N) * albedo * (1.0 - _Metallic);
                float3 refl = reflect(-V, N);
                float3 envCol = lerp(float3(0.72,0.78,0.86), float3(0.42,0.58,0.86), saturate(refl.y*0.5+0.5));
                float3 F0 = lerp(float3(0.04,0.04,0.04), albedo, _Metallic);
                float3 envSpec = envCol * F0 * (1.0 - rough) * (0.5 + 0.5*pow(1.0 - saturate(dot(N,V)), 3.0));
                float3 envDif = envCol * albedo * 0.15 * (1.0 - _Metallic);
                col += amb + envSpec + envDif + _EmissionColor.rgb * _EmissionStrength;

                // gamma-space project: no extra conversion needed (color space Gamma)
                return half4(col, 1.0);
            }
            ENDHLSL
        }

        // ---------------- ShadowCaster ----------------
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back
            HLSLPROGRAM
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma target 4.5
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct SApp { float4 positionOS:POSITION; float3 normalOS:NORMAL; };
            struct SVar { float4 positionCS:SV_POSITION; };
            SVar ShadowVert(SApp IN)
            {
                SVar OUT;
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                OUT.positionCS = positionCS;
                return OUT;
            }
            half4 ShadowFrag(SVar IN) : SV_Target { return 0; }
            ENDHLSL
        }

        // ---------------- DepthOnly ----------------
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back
            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma target 4.5
            struct DApp { float4 positionOS:POSITION; };
            struct DVar { float4 positionCS:SV_POSITION; };
            DVar DepthVert(DApp IN)
            {
                DVar OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }
            half4 DepthFrag(DVar IN) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
