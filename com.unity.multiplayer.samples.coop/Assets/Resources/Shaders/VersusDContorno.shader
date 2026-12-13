// Contorno de dibujo animado (casco invertido) para personajes, props y escenario.
// Lo agrega ClientToonOutline como material extra en cada renderer; vive en Resources para que
// entre al build aunque ningun material de disco lo use.
// La normal para inflar viene del tangente (ClientToonOutline guarda ahi la normal suavizada,
// asi el contorno no se abre en las esquinas de los modelos low-poly y acompaña el skinning).
Shader "VersusD/Contorno"
{
    Properties
    {
        _OutlineColor ("Color", Color) = (0.07, 0.06, 0.11, 1)
        _OutlineWidth ("Ancho (px a 1080)", Float) = 2.2
        _UseTangent ("Normal suavizada en el tangente", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }

        Pass
        {
            Name "Contorno"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
                float _UseTangent;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 n = v.normalOS;
                if (_UseTangent > 0.5 && dot(v.tangentOS.xyz, v.tangentOS.xyz) > 0.01) n = v.tangentOS.xyz;

                float4 clip = TransformObjectToHClip(v.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(n);
                float2 dir = mul((float3x3)UNITY_MATRIX_VP, nWS).xy;
                float len = length(dir);
                dir = len > 1e-5 ? dir / len : float2(0, 0);
                dir.x *= _ScreenParams.y / _ScreenParams.x;

                // Ancho fijo en pixeles cerca; se afina con la distancia para que lo lejano no
                // quede todo negro.
                float px = _OutlineWidth * saturate(9.0 / max(clip.w, 0.01));
                px = max(px, _OutlineWidth * 0.45);
                clip.xy += dir * (px * 2.0 / 1080.0) * clip.w;
                o.positionCS = clip;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return _OutlineColor;
            }
            ENDHLSL
        }
    }
}
