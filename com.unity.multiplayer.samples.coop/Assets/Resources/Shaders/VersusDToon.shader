// El sombreado toon de VersusD, para personajes y escenario. Reemplaza en runtime al SG_Toon de
// los personajes y al URP Lit del escenario (ClientToonOutline, ClientToonPaint,
// ClientArenaVisuals): todo con la misma luz.
//  - Una sombra con corte nitido y de color calido-violeta (nunca gris sucio): biblia de arte.
//  - Sombras proyectadas del sol, tambien en banda.
//  - Luces puntuales (faroles, fogones) en banda.
//  - Borde de luz crema fino para despegar a los jugadores del fondo; sin brillo de plastico.
// Mismos nombres de propiedades que el SG_Toon (_Color, _MainTex, _RimColor, ...): el tinte de
// las barras (ClientBarraTint) sigue andando sin cambios.
//  - El detalle de superficie (tela, madera, chapa, piedra, pasto) va adentro de este mismo
//    dibujado: antes era un material aparte que volvia a dibujar cada objeto encima. Con
//    _DetailStrength en 0 no se calcula.
Shader "VersusD/Toon"
{
    Properties
    {
        _MainTex ("Textura", 2D) = "white" {}
        _Color ("Color", Color) = (1, 1, 1, 1)
        _ShadeColor ("Color de la sombra", Color) = (0.62, 0.53, 0.74, 1)
        _ShadeEdge ("Corte de la sombra", Range(-1, 1)) = 0.05
        _ShadeSoft ("Suavidad del corte", Range(0.001, 0.5)) = 0.035
        _RimColor ("Borde de luz", Color) = (0.96, 0.91, 0.82, 1)
        _RimAmount ("Ancho del borde (mas alto, mas fino)", Range(0, 1)) = 0.74
        _RimThreshold ("Borde solo del lado iluminado", Range(0, 2)) = 0.2
        _RimStrength ("Fuerza del borde", Range(0, 1)) = 0.5
        _AmbientColor ("Ambiente (compatibilidad)", Color) = (0.4, 0.4, 0.4, 1)
        _Glossiness ("Brillo (compatibilidad, sin uso)", Float) = 32
        _SpecularColor ("Especular (compatibilidad, sin uso)", Color) = (0, 0, 0, 1)
        _DetailKind ("Detalle: tipo (0 tela, 1 madera, 2 chapa, 3 piedra, 4 pasto, 5 grano)", Float) = 0
        _DetailStrength ("Detalle: fuerza (0 apagado)", Float) = 0
        _DetailScale ("Detalle: escala", Float) = 1
        _DetailSpace ("Detalle: coordenadas (0 reposo, 1 objeto, 2 mundo)", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            half4 _Color;
            half4 _ShadeColor;
            half _ShadeEdge;
            half _ShadeSoft;
            half4 _RimColor;
            half _RimAmount;
            half _RimThreshold;
            half _RimStrength;
            half4 _AmbientColor;
            half _Glossiness;
            half4 _SpecularColor;
            float _DetailKind;
            float _DetailStrength;
            float _DetailScale;
            float _DetailSpace;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardToon"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float3 restOS : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                half fog : TEXCOORD3;
                // Detalle: xyz el punto en el espacio del patron, w cuanto se ve (lejos se apaga).
                float4 detailP : TEXCOORD4;
                float3 detailN : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float vdHash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float vdNoise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(vdHash(i), vdHash(i + float3(1, 0, 0)), f.x),
                                 lerp(vdHash(i + float3(0, 1, 0)), vdHash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(vdHash(i + float3(0, 0, 1)), vdHash(i + float3(1, 0, 1)), f.x),
                                 lerp(vdHash(i + float3(0, 1, 1)), vdHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            float vdFbm(float3 x)
            {
                return vdNoise(x) * 0.6 + vdNoise(x * 2.03) * 0.28 + vdNoise(x * 4.1) * 0.12;
            }

            // Un patron 2D en un plano; se mezcla en tres planos segun la normal.
            float vdPattern2(float2 uv, float3 p)
            {
                if (_DetailKind < 0.5)
                {
                    // Tela: trama de hilos cruzados, finita, con un poco de ruido.
                    float2 w = abs(sin(uv * 150.0));
                    return saturate(0.55 * (1.0 - w.x * w.y) + 0.45 * vdNoise(p * 40.0));
                }

                if (_DetailKind < 1.5)
                {
                    // Madera: vetas a lo largo, onduladas.
                    float v = sin((uv.y * 3.0 + vdFbm(p * 2.5) * 3.5) * 18.0);
                    return saturate(0.5 + 0.5 * v) * 0.8 + vdNoise(p * 30.0) * 0.2;
                }

                // Chapa: ondas del acanalado y rayones.
                float c = 0.5 + 0.5 * sin(uv.x * 39.0);
                return c * 0.65 + vdNoise(float3(uv.x * 60.0, uv.y * 2.0, 0)) * 0.35;
            }

            // Cuanto oscurece el detalle en este punto: 1 nada, menos es mas marcado.
            half vdDetail(float3 p, float3 n, half fade)
            {
                float d;
                if (_DetailKind > 2.5)
                {
                    if (_DetailKind < 3.5) d = vdFbm(p * 1.6) * 0.7 + step(0.82, vdNoise(p * 22.0)) * 0.3;
                    else if (_DetailKind < 4.5) d = vdFbm(p * 0.45) * 0.6 + vdNoise(p * float3(26.0, 4.0, 26.0)) * 0.4;
                    else d = vdFbm(p * 9.0);
                }
                else
                {
                    float3 w = pow(abs(normalize(n)), 4.0);
                    w /= max(w.x + w.y + w.z, 1e-4);
                    d = vdPattern2(p.zy, p) * w.x + vdPattern2(p.xz, p) * w.y + vdPattern2(p.xy, p) * w.z;
                }

                return 1.0 - _DetailStrength * fade * d;
            }

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.fog = ComputeFogFactor(p.positionCS.z);

                // Reposo: la pose sin animar (personajes). Objeto: la malla en metros (props, que se
                // mueven con el personaje). Mundo: el escenario, que no se mueve.
                float3 objectScale = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21),
                                            length(UNITY_MATRIX_M._m02_m12_m22));
                float3 dp = _DetailSpace > 1.5 ? p.positionWS
                    : (_DetailSpace > 0.5 ? v.positionOS.xyz * objectScale : v.restOS);
                o.detailP = float4(dp * _DetailScale, saturate(1.0 - (p.positionCS.w - 12.0) / 30.0));
                o.detailN = _DetailSpace > 1.5 ? o.normalWS : v.normalOS;
                return o;
            }

            half Band(half x)
            {
                return smoothstep(_ShadeEdge - _ShadeSoft, _ShadeEdge + _ShadeSoft, x);
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb * _Color.rgb;
                // El detalle: mismo valor para todo el material, asi que la rama es pareja y lo
                // apagado (celular, efectos) no paga el ruido.
                UNITY_BRANCH
                if (_DetailStrength > 0.001 && i.detailP.w > 0.001)
                    albedo *= vdDetail(i.detailP.xyz, i.detailN, i.detailP.w);
                float3 n = normalize(i.normalWS);
                float3 viewDir = GetWorldSpaceNormalizeViewDir(i.positionWS);

                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half ndl = dot(n, mainLight.direction);
                half lit = Band(ndl) * smoothstep(0.3, 0.7, mainLight.shadowAttenuation);

                // La luz del sol, con tope para que de dia no queme el color.
                half3 sun = min(mainLight.color, half3(1.5, 1.5, 1.5));
                // La sombra no es negra: el color propio, corrido a violeta, con el cielo encima.
                half3 sky = max(SampleSH(n), half3(0.25, 0.25, 0.25));
                half3 shade = albedo * _ShadeColor.rgb * (0.55 + 0.45 * sky);
                half3 color = lerp(shade, albedo * max(sun, half3(0.6, 0.6, 0.6)), lit);

                #if defined(_ADDITIONAL_LIGHTS)
                {
                    uint count = GetAdditionalLightsCount();
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.positionWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                    LIGHT_LOOP_BEGIN(count)
                        Light light = GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1));
                        half atten = light.distanceAttenuation * light.shadowAttenuation;
                        half band = Band(dot(n, light.direction)) * smoothstep(0.02, 0.12, atten);
                        color += albedo * light.color * min(atten, 1.0) * band * 0.9;
                    LIGHT_LOOP_END
                }
                #endif

                // Borde de luz: fino, mas del lado del sol.
                half rimDot = 1.0 - saturate(dot(viewDir, n));
                half rim = smoothstep(_RimAmount - 0.02, _RimAmount + 0.02, rimDot * pow(saturate(ndl * 0.5 + 0.5), _RimThreshold));
                color += _RimColor.rgb * rim * _RimStrength;

                color = MixFog(color, i.fog);
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(v.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDirection = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirection = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = positionCS;
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
