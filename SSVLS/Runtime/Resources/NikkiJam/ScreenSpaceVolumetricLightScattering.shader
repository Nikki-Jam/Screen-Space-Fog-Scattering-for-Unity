Shader "Hidden/Nikki Jam/Screen Space Volumetric Light Scattering"
{
    HLSLINCLUDE
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch switch2
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/VolumeRendering.hlsl"
    #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Filtering.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Lighting/VolumetricLighting/VBuffer.hlsl"
    TEXTURE3D(_VBufferLighting);
    TEXTURE2D_X(_NJVLScene);
    TEXTURE2D_X(_NJVLInput);
    float4 _NJVLLight;  // intensity, start, end, sky
    float4 _NJVLFilter; // depth tolerance (m), minimum total taps, path checks, redistribution
    float4 _NJVLAxis;   // one-dimensional support radius in camera UV
    float4 _NJVLSize;   // buffer dimensions and reciprocal dimensions
    float4 _NJVLTint;   // tint, debug view
    float4 _NJVLShadow; // shadow preservation, small-radius blend, camera depth guide
    struct Attributes { uint vertexID : SV_VertexID; UNITY_VERTEX_INPUT_INSTANCE_ID };
    struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
    Varyings Vert(Attributes input)
    {
        Varyings output;
        UNITY_SETUP_INSTANCE_ID(input);
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
        output.positionCS = GetFullScreenTriangleVertexPosition(input.vertexID);
        output.uv = GetFullScreenTriangleTexCoord(input.vertexID);
        return output;
    }
    float4 Scene(float2 uv)
    {
        return SAMPLE_TEXTURE2D_X_LOD(_NJVLScene, s_linear_clamp_sampler,
            ClampAndScaleUVForBilinearPostProcessTexture(uv), 0);
    }
    // Negative depths mark sky, so geometry and sky never blend accidentally.
    float SurfaceDepth(float2 uv)
    {
        uint2 pixel = (uint2)clamp(uv * _ScreenSize.xy, 0.0, _ScreenSize.xy - 1.0);
        float depth = LoadCameraDepth(pixel);
        if (IsSky(depth)) return -1.0;
        float2 center = (float2(pixel) + 0.5) * _ScreenSize.zw;
        float3 delta = ComputeWorldSpacePosition(center, depth, UNITY_MATRIX_I_VP) - GetCurrentViewPosition();
        float distance = IsPerspectiveProjection() ? length(delta) : dot(delta, GetViewForwardDir());
        return clamp(distance, 0.0, 65000.0);
    }
    float3 IntegratedLight(float2 uv, float distance)
    {
        float4 value = SampleVBuffer(TEXTURE3D_ARGS(_VBufferLighting, s_linear_clamp_sampler),
            uv, distance, _VBufferViewportSize, _VBufferLightingViewportScale.xyz,
            _VBufferLightingViewportLimit.xyz, _VBufferDistanceEncodingParams,
            _VBufferDistanceDecodingParams, true, _VolumetricFilteringEnabled == 0, false);
        // HDRP radiance is already pre-exposed. Do not apply exposure again.
        return DelinearizeRGBA(value).rgb;
    }
    float EyeDepth(float2 uv)
    {
        uint2 pixel = (uint2)clamp(uv * _ScreenSize.xy, 0.0, _ScreenSize.xy - 1.0);
        float d = LoadCameraDepth(pixel);
        return IsSky(d) ? -1.0 : min(LinearEyeDepth(d, _ZBufferParams), 65000.0);
    }
    float3 ExtractLight(float2 uv, float depth)
    {
        if (_FogEnabled == 0 || _EnableVolumetricFog == 0 || (depth < 0.0 && _NJVLLight.w == 0.0)) return 0.0;
        float end = min(min(depth < 0.0 ? _NJVLLight.z : depth, _NJVLLight.z), _VBufferLastSliceDist);
        if (end <= _NJVLLight.y) return 0.0;
        float3 light = IntegratedLight(uv, end);
        UNITY_BRANCH if (_NJVLLight.y > 0.0) light -= IntegratedLight(uv, _NJVLLight.y);
        // Keep camera attenuation: this is a radiance segment, not a fog-opacity mask.
        return min(60000.0, float3(SanitizePositiveFinite(light.r),
            SanitizePositiveFinite(light.g), SanitizePositiveFinite(light.b)));
    }
    float DepthWeight(float a, float b)
    {
        if ((a < 0.0) != (b < 0.0)) return 0.0;
        if (a < 0.0) return 1.0;
        float delta = abs(a - b) / max(_NJVLFilter.x, 0.01);
        return exp2(-4.0 * delta * delta);
    }
    float EncodeDepth(float depth) { return depth < 0.0 ? -1.0 : log2(1.0 + depth); }
    float DecodeDepth(float depth) { return depth < 0.0 ? -1.0 : exp2(depth) - 1.0; }
    float2 DepthUV(float2 uv)
    {
        float2 q = (clamp(floor(uv * _NJVLSize.xy), 0.0, _NJVLSize.xy - 1.0) + 0.5) * _NJVLSize.zw;
        return _NJVLShadow.z > 0.0
            ? (clamp(floor(q * _ScreenSize.xy), 0.0, _ScreenSize.xy - 1.0) + 0.5) * _ScreenSize.zw : q;
    }
    float4 ReadBuffer(float2 uv)
    {
        float4 value = SAMPLE_TEXTURE2D_X_LOD(_NJVLInput, s_point_clamp_sampler, uv, 0);
        // Geometry must not inherit FP16 log-depth quantization from radiance.
        // Sample the original camera depth at the same working-texel center.
        // The alpha fallback is for standalone filter fixtures without a camera.
        value.a = _NJVLShadow.z > 0.0 ? EyeDepth(DepthUV(uv)) : DecodeDepth(value.a);
        return value;
    }
    // Inverse eye depth is affine on a perspective-projected plane. Selecting the smaller
    // one-sided slope avoids fitting a plane across a foreground silhouette.
    float2 SurfaceSlope(float2 uv, float depth)
    {
        if (depth <= 0.0) return 0.0;
        float2 d = _NJVLSize.zw;
        float l = ReadBuffer(uv - float2(d.x, 0)).a;
        float r = ReadBuffer(uv + float2(d.x, 0)).a;
        float b = ReadBuffer(uv - float2(0, d.y)).a;
        float t = ReadBuffer(uv + float2(0, d.y)).a;
        float c = rcp(max(depth, 0.001));
        float2 p = DepthUV(uv);
        // The working size seldom divides the camera size exactly. Derive the
        // plane from the actual sampled camera pixels, including their spacing.
        float dl = l > 0.0 ? (c - rcp(l)) / max(p.x - DepthUV(uv - float2(d.x, 0)).x, 1e-7) : 0.0;
        float dr = r > 0.0 ? (rcp(r) - c) / max(DepthUV(uv + float2(d.x, 0)).x - p.x, 1e-7) : 0.0;
        float db = b > 0.0 ? (c - rcp(b)) / max(p.y - DepthUV(uv - float2(0, d.y)).y, 1e-7) : 0.0;
        float dt = t > 0.0 ? (rcp(t) - c) / max(DepthUV(uv + float2(0, d.y)).y - p.y, 1e-7) : 0.0;
        return float2(abs(dl) < abs(dr) ? dl : dr, abs(db) < abs(dt) ? db : dt);
    }
    float PredictedDepth(float depth, float2 slope, float2 offset)
    {
        if (depth <= 0.0) return depth;
        return rcp(max(rcp(depth) + dot(slope, offset), 1.0 / 65000.0));
    }
    float4 ReadSurface(float2 uv, float depth, float2 slope, float2 origin)
    {
        float2 grid = uv * _NJVLSize.xy - 0.5;
        float2 base = floor(grid), f = frac(grid);
        float3 sum = 0.0;
        float total = 0.0;
        UNITY_UNROLL for (int y = 0; y < 2; ++y)
        {
            UNITY_UNROLL for (int x = 0; x < 2; ++x)
            {
                float2 q = (clamp(base + float2(x,y), 0.0, _NJVLSize.xy - 1.0) + 0.5) * _NJVLSize.zw;
                float4 tap = ReadBuffer(q);
                float2 bilinear = lerp(1.0 - f, f, float2(x,y));
                float w = bilinear.x * bilinear.y * DepthWeight(PredictedDepth(depth, slope, DepthUV(q) - DepthUV(origin)), tap.a);
                sum += tap.rgb * w;
                total += w;
            }
        }
        return float4(sum / max(total, 1e-6), total);
    }
    float4 ExtractFrag(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        float depth = SurfaceDepth(input.uv);
        return float4(ExtractLight(input.uv, depth), EncodeDepth(EyeDepth(input.uv)));
    }
    float DepthPathOcclusion(float receiverEye, float tapEye, float pathEye, float t)
    {
        if (receiverEye <= 0.0 || tapEye <= 0.0 || pathEye <= 0.0) return 0.0;
        float expected = rcp(lerp(rcp(receiverEye), rcp(tapEye), t));
        float bias = max(0.05, expected * 0.01);
        return saturate((expected - pathEye - bias) / max(0.05, expected * 0.05));
    }
    float4 ScatterVolume(float2 origin)
    {
        // Filter the medium in front of the receiver, not the final radiance
        // integrated to an unrelated wall. Cross-surface bilateral filtering of
        // integrated light creates rectangular seams and repeats silhouettes.
        float receiver = SurfaceDepth(origin);
        float receiverEye = EyeDepth(origin);
        float receiverEnd = receiver < 0.0 ? _NJVLLight.z : min(receiver, _NJVLLight.z);
        float3 sum = ExtractLight(origin, receiver);
        float total = 1.0;
        int count = clamp((int)_NJVLFilter.y, 32, 96);
        UNITY_LOOP for (int i = 0; i < count; ++i)
        {
            // Equal-weight samples drawn from a truncated circular Gaussian.
            float u = (i + 0.5) / count;
            float radius = sqrt(-log(1.0 - u * 0.988891) / 4.5);
            float angle = i * 2.39996323;
            float2 uv = origin + float2(cos(angle), sin(angle)) * radius * _NJVLAxis.xy;
            if (any(uv < 0.0) || any(uv > 1.0)) continue;
            float tapDepth = SurfaceDepth(uv);
            float end = min(receiverEnd, tapDepth < 0.0 ? _NJVLLight.z : tapDepth);
            float occlusion = 0.0;
            UNITY_BRANCH if (_NJVLFilter.z > 0.0 || _NJVLShadow.x > 0.0)
            {
                // A foreground blocker clips the visible medium. It does not
                // zero an entire sample based on a fitted wall/ceiling plane.
                float tapEye = EyeDepth(uv);
                UNITY_UNROLL for (int step = 1; step <= 3; ++step)
                {
                    float t = step * 0.25;
                    float2 pathUV = lerp(origin, uv, t);
                    float pathDepth = SurfaceDepth(pathUV);
                    if (_NJVLFilter.z > 0.0 && pathDepth > 0.0)
                        end = min(end, pathDepth + max(0.01, pathDepth * 0.002));
                    // A dark cone boundary is not an occluder. Only suppress
                    // halo transfer when depth reveals a foreground object
                    // between the endpoints. Reciprocal eye depth is affine
                    // along a plane, so floors and ceilings remain continuous.
                    float pathEye = EyeDepth(pathUV);
                    occlusion = max(occlusion, DepthPathOcclusion(receiverEye, tapEye, pathEye, t));
                }
            }
            sum += ExtractLight(uv, end) * (1.0 - occlusion * _NJVLShadow.x);
            total += 1.0;
        }
        return float4(sum / total, EncodeDepth(EyeDepth(origin)));
    }
    float4 ScatterFrag(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        if (_NJVLShadow.z > 0.0) return ScatterVolume(input.uv);
        float4 center = ReadBuffer(input.uv);
        float3 sum = center.rgb;
        float total = 1.0;
        int pairs = clamp((int)(_NJVLFilter.y * 0.5), 2, 32);
        float2 slope = SurfaceSlope(input.uv, center.a);
        UNITY_LOOP for (int i = -pairs; i <= pairs; ++i)
        {
            if (i == 0) continue;
            float r = (float)i / pairs;
            float2 uv = input.uv + r * _NJVLAxis.xy;
            if (any(uv < 0.0) || any(uv > 1.0)) continue;
            float4 tap = ReadSurface(uv, center.a, slope, input.uv);
            float weight = exp2(-6.49212768 * r * r) * tap.a;
            UNITY_BRANCH if (_NJVLFilter.z > 0.0 && weight > 1e-4)
            {
                // Multiple path samples catch blockers missed by a single midpoint.
                // Visibility is independent of a permissive surface-blending tolerance.
                UNITY_UNROLL for (int step = 1; step <= 3; ++step)
                {
                    float t = step * 0.25;
                    // ReadBuffer is point sampled. Compare the two depths at the
                    // SAME texel center: an unsnapped prediction treats a sloped
                    // floor/ceiling as a blocker every time the nearest texel changes.
                    float2 pathUV = lerp(input.uv, uv, t);
                    pathUV = (clamp(floor(pathUV * _NJVLSize.xy), 0.0, _NJVLSize.xy - 1.0) + 0.5) * _NJVLSize.zw;
                    float expected = PredictedDepth(center.a, slope, DepthUV(pathUV) - DepthUV(input.uv));
                    float actual = ReadBuffer(pathUV).a;
                    if ((expected < 0.0) != (actual < 0.0)) weight = 0.0;
                    else if (expected > 0.0)
                    {
                        float bias = max(0.05, expected * 0.005);
                        float blocker = max(0.0, expected - actual - bias) / bias;
                        weight *= exp2(-4.0 * blocker * blocker);
                    }
                }
            }
            sum += tap.rgb * weight;
            total += weight;
        }
        return float4(sum / total, EncodeDepth(center.a));
    }
    float3 Upsample(float2 uv, float depth, float3 fallback)
    {
        float2 grid = uv * _NJVLSize.xy - 0.5;
        float2 base = floor(grid);
        float2 f = frac(grid);
        float3 sum = 0.0;
        float total = 0.0;
        UNITY_UNROLL for (int y = 0; y < 2; ++y)
        {
            UNITY_UNROLL for (int x = 0; x < 2; ++x)
            {
                float2 q = (clamp(base + float2(x,y), 0.0, _NJVLSize.xy - 1.0) + 0.5) * _NJVLSize.zw;
                float4 tap = ReadBuffer(q);
                float2 bilinear = lerp(1.0 - f, f, float2(x,y));
                float weight = bilinear.x * bilinear.y * DepthWeight(depth, tap.a);
                sum += tap.rgb * weight;
                total += weight;
            }
        }
        // No matching low-resolution surface: retain the exact full-resolution light.
        return total > 1e-5 ? sum / total : fallback;
    }
    float4 DenoiseFrag(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        float4 center = ReadBuffer(input.uv);
        float3 sum = 0.0;
        float total = 0.0;
        // Two dense separable passes reconstruct the circular sample pattern.
        // Bilinear radiance avoids snapping reconstruction taps between pixels.
        UNITY_UNROLL for (int i = -4; i <= 4; ++i)
        {
                float2 uv = input.uv + i * _NJVLAxis.xy;
                float4 tap = ReadBuffer(uv);
                tap.rgb = SAMPLE_TEXTURE2D_X_LOD(_NJVLInput, s_linear_clamp_sampler, uv, 0).rgb;
                float geometry = 1.0;
                if ((center.a < 0.0) != (tap.a < 0.0)) geometry = 0.0;
                else if (center.a > 0.0)
                {
                    float tolerance = max(0.05, min(_NJVLFilter.x, center.a * 0.1));
                    float delta = (center.a - tap.a) / tolerance;
                    geometry = exp2(-4.0 * delta * delta);
                }
                float weight = exp2(-0.25 * i*i) * geometry;
                sum += tap.rgb * weight;
                total += weight;
        }
        return float4(sum / max(total, 1e-6), EncodeDepth(center.a));
    }
    float3 PreserveBeamCore(float3 raw, float3 filtered)
    {
        // Spread controls the halo, not the brightness of the source beam.
        // Normalized filtering lowers peaks; keep the exact original core and
        // preserve occlusion during sampling, independently of radiance.
        float3 halo = max(filtered - raw, 0.0);
        return raw + halo;
    }
    float4 CompositeFrag(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        float4 scene = Scene(input.uv);
        float depth = SurfaceDepth(input.uv);
        float3 raw = ExtractLight(input.uv, depth);
        float3 scattered = Upsample(input.uv, EyeDepth(input.uv), raw);
        scattered = PreserveBeamCore(raw, scattered);
        if (_NJVLTint.w == 2.0) return float4(scattered, scene.a);
        // Intensity may boost the scattered layer, but must never subtract the
        // original segment more than once. Bound that segment by the camera
        // color too: reconstruction/transparent surfaces can differ from VBuffer.
        float3 removed = min(raw, max(scene.rgb, 0.0)) * saturate(_NJVLLight.x * _NJVLFilter.w);
        float3 added = scattered * _NJVLTint.rgb * _NJVLLight.x;
        if (_NJVLTint.w == 3.0) return float4(abs(added - removed), scene.a);
        return float4(lerp(scene.rgb, max(0.0, scene.rgb - removed + added), _NJVLShadow.y), scene.a);
    }
    float4 PreviewFrag(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        return float4(ExtractLight(input.uv, SurfaceDepth(input.uv)), Scene(input.uv).a);
    }
    ENDHLSL
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        Cull Off ZWrite Off ZTest Always Blend Off
        Pass
        {
            Name "Extract"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ExtractFrag
            ENDHLSL
        }
        Pass
        {
            Name "Scatter"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ScatterFrag
            ENDHLSL
        }
        Pass
        {
            Name "Composite"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment CompositeFrag
            ENDHLSL
        }
        Pass
        {
            Name "Preview"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment PreviewFrag
            ENDHLSL
        }
        Pass
        {
            Name "Denoise"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment DenoiseFrag
            ENDHLSL
        }
    }
    Fallback Off
}
