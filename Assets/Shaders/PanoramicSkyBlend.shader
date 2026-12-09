Shader "Forest Road/Panoramic Sky Blend"
{
    Properties
    {
        [NoScaleOffset] _NeutralTex ("Neutral panorama", 2D) = "grey" {}
        [NoScaleOffset] _UtopianTex ("Utopian panorama", 2D) = "grey" {}
        [NoScaleOffset] _DystopianTex ("Dystopian panorama", 2D) = "grey" {}
        _NeutralTint ("Neutral tint", Color) = (0.5, 0.5, 0.5, 1)
        _UtopianTint ("Utopian tint", Color) = (0.5, 0.5, 0.5, 1)
        _DystopianTint ("Dystopian tint", Color) = (0.5, 0.5, 0.5, 1)
        _Exposures ("Exposures", Vector) = (1, 1, 1, 0)
        _Turns ("Rotations in turns", Vector) = (0, 0, 0, 0)
        _Weights ("Sky weights", Vector) = (1, 0, 0, 0)
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"

            sampler2D _NeutralTex, _UtopianTex, _DystopianTex;
            half4 _NeutralTint, _UtopianTint, _DystopianTint;
            float4 _Exposures, _Turns, _Weights;

            struct Attributes
            {
                float4 position : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 direction : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position = UnityObjectToClipPos(input.position);
                output.direction = input.position.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 direction = normalize(input.direction);
                float latitude = 0.5 + asin(clamp(direction.y, -1.0, 1.0)) / UNITY_PI;
                float longitude = 0.5 - atan2(direction.z, direction.x) / (2.0 * UNITY_PI);
                float3 u = frac(longitude + _Turns.xyz);

                half3 neutral = tex2D(_NeutralTex, float2(u.x, latitude)).rgb * _NeutralTint.rgb;
                half3 utopian = tex2D(_UtopianTex, float2(u.y, latitude)).rgb * _UtopianTint.rgb;
                half3 dystopian = tex2D(_DystopianTex, float2(u.z, latitude)).rgb * _DystopianTint.rgb;
                float3 gains = _Weights.xyz * _Exposures.xyz;
                half3 color = neutral * gains.x + utopian * gains.y + dystopian * gains.z;
                return half4(color * unity_ColorSpaceDouble.rgb, 1);
            }
            ENDCG
        }
    }
}
