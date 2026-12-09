Shader "LastSignal/TropicalOceanURP"
{
    Properties
    {
        _ShallowColor ("Shallow Turquoise", Color) = (0.10, 0.66, 0.63, 0.72)
        _DeepColor ("Deep Navy Teal", Color) = (0.02, 0.13, 0.22, 0.94)
        _SkyColor ("Fresnel Sky Reflection", Color) = (0.62, 0.80, 0.90, 1.0)
        _FoamColor ("Shoreline Foam Color", Color) = (0.92, 0.96, 0.98, 1.0)
        _NormalMapA ("Wave Normal A", 2D) = "bump" {}
        _NormalMapB ("Wave Normal B", 2D) = "bump" {}
        _NormalTilingA ("Tiling A", Vector) = (120, 120, 0.018, 0.012)
        _NormalTilingB ("Tiling B", Vector) = (260, 260, -0.014, 0.020)
        _NormalStrength ("Normal Strength", Range(0.0, 2.0)) = 0.65
        _DepthScale ("Depth Absorption Scale", Range(0.02, 1.0)) = 0.22
        _FoamDepth ("Shore Foam Depth (m)", Range(0.1, 4.0)) = 1.45
        _FresnelPower ("Fresnel Power", Range(1.0, 8.0)) = 4.0
        _SpecularPower ("Sun Specular Sharpness", Range(8.0, 512.0)) = 180.0
        _SpecularIntensity ("Sun Specular Intensity", Range(0.0, 4.0)) = 1.65
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float fogCoord : TEXCOORD3;
            };

            TEXTURE2D(_NormalMapA);
            SAMPLER(sampler_NormalMapA);
            TEXTURE2D(_NormalMapB);
            SAMPLER(sampler_NormalMapB);

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half4 _SkyColor;
                half4 _FoamColor;
                float4 _NormalTilingA;
                float4 _NormalTilingB;
                half _NormalStrength;
                half _DepthScale;
                half _FoamDepth;
                half _FresnelPower;
                half _SpecularPower;
                half _SpecularIntensity;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.screenPos = ComputeScreenPos(posInputs.positionCS);
                output.uv = input.uv;
                output.fogCoord = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 1e-4);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeZ = LinearEyeDepth(rawDepth, _ZBufferParams);
                float waterEyeZ = input.screenPos.w;
                float depthDiff = max(0.0, sceneEyeZ - waterEyeZ);

                // Dual scrolling normal wave layers
                float2 uvA = input.uv * _NormalTilingA.xy + _Time.y * _NormalTilingA.zw;
                float2 uvB = input.uv * _NormalTilingB.xy + _Time.y * _NormalTilingB.zw;
                half3 nA = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMapA, sampler_NormalMapA, uvA), _NormalStrength);
                half3 nB = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMapB, sampler_NormalMapB, uvB), _NormalStrength * 0.75h);
                half3 nTS = normalize(half3(nA.xy + nB.xy, nA.z * nB.z));
                // Horizontal plane world normal
                half3 worldNormal = normalize(half3(nTS.x, nTS.z, nTS.y));

                half3 viewDirWS = normalize(GetWorldSpaceViewDir(input.positionWS));
                Light mainLight = GetMainLight();

                // Depth-based color absorption
                half absorb = saturate(1.0h - exp(-depthDiff * _DepthScale));
                half4 waterCol = lerp(_ShallowColor, _DeepColor, absorb);

                // Fresnel sky reflection
                half fresnel = pow(1.0h - saturate(dot(worldNormal, viewDirWS)), _FresnelPower);
                half3 finalRGB = lerp(waterCol.rgb, _SkyColor.rgb, fresnel * 0.65h);

                // Golden sunlight diffuse + specular sparkle
                half ndotl = saturate(dot(worldNormal, mainLight.direction));
                finalRGB += waterCol.rgb * mainLight.color * (ndotl * 0.25h);
                half3 halfVec = normalize(mainLight.direction + viewDirWS);
                half spec = pow(saturate(dot(worldNormal, halfVec)), _SpecularPower) * _SpecularIntensity;
                finalRGB += mainLight.color * spec;

                // Animated shoreline foam
                half waveFoam = 0.5h + 0.5h * sin(depthDiff * 10.0h - _Time.y * 2.4h + nTS.x * 4.0h);
                half foamZone = saturate(1.0h - depthDiff / max(0.05h, _FoamDepth));
                half foamFactor = saturate(foamZone * (0.55h + 0.45h * waveFoam));
                finalRGB = lerp(finalRGB, _FoamColor.rgb, foamFactor * 0.85h);

                half alpha = saturate(max(waterCol.a, foamFactor * 0.92h));
                finalRGB = MixFog(finalRGB, input.fogCoord);
                return half4(finalRGB, alpha);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
