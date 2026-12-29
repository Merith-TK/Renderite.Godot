const int TFUWrap = 3;
const int TFVWrap = 12;
const int TFFilter = 48;
const int TFProfile = 192;

const int TFUWrapRepeat = 0 << 0;
const int TFUWrapClamp = 1 << 0;
const int TFUWrapMirror = 2 << 0;
const int TFUWrapMirrorOnce = 3 << 0;

const int TFVWrapRepeat = 0 << 2;
const int TFVWrapClamp = 1 << 2;
const int TFVWrapMirror = 2 << 2;
const int TFVWrapMirrorOnce = 3 << 2;

const int TFFilterNearest = 0 << 4;
const int TFFilterLinear = 1 << 4;
const int TFFilterAnisotropic = 2 << 4;

const int TFProfileLinear = 1 << 6;
const int TFProfileSRGB = 2 << 6;

// render textures are upside down
const int TFFlipV = 1 << 8;
// and mirrors are also mirrored
const int TFFlipU = 1 << 9;

float PingPong(float value)
{
    return abs(mod(value + 1.0, 2.0) - 1.0);
}
// size: of the mip level that gets sampled. for the samplers that repeat, so anything else has to stay half a texel away from
// the edges, or it would blend with the opposite one. see _ClampedCoordinates for the other one
vec2 WrapCoordinates(vec2 uv, int flags, ivec2 size)
{
    vec2 edge = 0.5 / vec2(size);
    float x, y;

    int uWrap = flags & TFUWrap;
    int vWrap = flags & TFVWrap;

    if (uWrap == TFUWrapClamp)
    {
        x = clamp(uv.x, 0.0, 1.0);
    }
    else if (uWrap == TFUWrapMirror)
    {
        x = PingPong(uv.x);
    }
    else if (uWrap == TFUWrapMirrorOnce)
    {
        x = PingPong(clamp(uv.x, -1.0, 2.0));
    }
    else
    {
        x = uv.x;
    }

    if (vWrap == TFVWrapClamp)
    {
        y = clamp(uv.y, 0.0, 1.0);
    }
    else if (vWrap == TFVWrapMirror)
    {
        y = PingPong(uv.y);
    }
    else if (vWrap == TFVWrapMirrorOnce)
    {
        y = PingPong(clamp(uv.y, -1.0, 2.0));
    }
    else
    {
        y = uv.y;
    }

    if (uWrap != TFUWrapRepeat) x = clamp(x, edge.x, 1.0 - edge.x);
    if (vWrap != TFVWrapRepeat) y = clamp(y, edge.y, 1.0 - edge.y);

    if ((flags & TFFlipU) != 0) x = 1.0 - x;
    if ((flags & TFFlipV) != 0) y = 1.0 - y;

    return vec2(x, y);
}

#define fmod(x, y) (x - y * trunc(x/y))

vec2 PolarUV(vec2 rawUv, float radiusPow)
{
	const float ANGLE_LENGTH = (3.141592653589 * 2.0);
	const float DIV_ANGLE = 1.0 / ANGLE_LENGTH;

	float radius = pow(length(rawUv), radiusPow);
	float angle = atan(rawUv.x, rawUv.y) + ANGLE_LENGTH * 0.5;

	return vec2(angle * DIV_ANGLE, radius);
}
vec2 TransformPolarMapping(vec2 polarUv, vec4 tex_ST/*, out vec2 uvddx, out vec2 uvddy*/)
{
	polarUv = polarUv * tex_ST.xy + tex_ST.zw;
    /*
	float x0 = polarUv.x;
	float x1 = fmod(abs(polarUv.x) + 0.5, 1.0);

	vec2 coord0 = vec2(x0, polarUv.y);
	vec2 coord1 = vec2(x1, polarUv.y);

	vec2 uvddx0 = dFdx(coord0);
	vec2 uvddy0 = dFdy(coord0);
	vec2 uvddx1 = dFdx(coord1);
	vec2 uvddy1 = dFdy(coord1);

	uvddx = uvddx0;
	uvddy = uvddy0;

	float l0 = length(uvddx0) + length(uvddy0);
	float l1 = length(uvddx1) + length(uvddy1);

	if (l1 < l0)
	{
		uvddx = uvddx1;
		uvddy = uvddy1;
	}
    */

	return polarUv;
}
vec2 PolarMapping(vec2 rawUv, vec4 tex_ST, float radiusPow/*, out vec2 uvddx, out vec2 uvddy*/)
{
	rawUv = PolarUV(rawUv, radiusPow);
	return TransformPolarMapping(rawUv, tex_ST/*, uvddx, uvddy*/);
}
vec2 TransformTex(vec2 tex, vec4 offset)
{
	return tex * offset.xy + offset.zw;
}

vec3 RGB_To_HSV_NoClip(inout vec3 RGB) 
{
	vec3 HSV;

	float minChannel, maxChannel;
	if (RGB.x > RGB.y) {
		maxChannel = RGB.x;
		minChannel = RGB.y;
	}
	else {
		maxChannel = RGB.y;
		minChannel = RGB.x;
	}

	if (RGB.z > maxChannel) maxChannel = RGB.z;
	if (RGB.z < minChannel) minChannel = RGB.z;

	HSV.xy = vec2(0);
	HSV.z = maxChannel;
	float delta = maxChannel - minChannel;             //Delta RGB value
	if (delta != 0.0) {                    // If gray, leave H  S at zero
		HSV.y = delta / HSV.z;
		vec3 delRGB = (HSV.zzz - RGB + 3.0 * delta) / (6.0 * delta);
		if (RGB.x == HSV.z) HSV.x = delRGB.z - delRGB.y;
		else if (RGB.y == HSV.z) HSV.x = (1.0 / 3.0) + delRGB.x - delRGB.z;
		else if (RGB.z == HSV.z) HSV.x = (2.0 / 3.0) + delRGB.y - delRGB.x;
	}
	return (HSV);
}

vec3 HSV_To_RGB(inout vec3 HSV) 
{
	vec3 RGB = vec3(HSV.z);

	float var_h = HSV.x * 6.0;
	float var_i = floor(var_h);
	float var_1 = HSV.z * (1.0 - HSV.y);
	float var_2 = HSV.z * (1.0 - HSV.y * (var_h - var_i));
	float var_3 = HSV.z * (1.0 - HSV.y * (1.0 - (var_h - var_i)));
	if (var_i == 0.0) { RGB = vec3(HSV.z, var_3, var_1); }
	else if (var_i == 1.0) { RGB = vec3(var_2, HSV.z, var_1); }
	else if (var_i == 2.0) { RGB = vec3(var_1, HSV.z, var_3); }
	else if (var_i == 3.0) { RGB = vec3(var_1, var_2, HSV.z); }
	else if (var_i == 4.0) { RGB = vec3(var_3, var_1, HSV.z); }
	else { RGB = vec3(HSV.z, var_1, var_2); }

	return (RGB);
}


// source_color uniforms are always decoded from sRGB and others never are, but unity decides by texture instead.
// decoded: whether the uniform has source_color
vec4 _ApplyTextureProfile(vec4 c, int flags, bool decoded)
{
    int profile = flags & TFProfile;
    if (decoded && profile == TFProfileLinear)
    {
        c.rgb = mix(1.055 * pow(max(c.rgb, vec3(0.0)), vec3(1.0 / 2.4)) - 0.055, c.rgb * 12.92, lessThan(c.rgb, vec3(0.0031308)));
    }
    else if (!decoded && profile == TFProfileSRGB)
    {
        c.rgb = mix(pow((max(c.rgb, vec3(0.0)) + 0.055) / 1.055, vec3(2.4)), c.rgb / 12.92, lessThan(c.rgb, vec3(0.04045)));
    }
    return c;
}

// Anisotropic textures have mipmaps, and the smaller the mip the further it reaches over the edge. Staying half a texel away
// from it like WrapCoordinates isn't enough then, the opposite edge would still show up as a thin line. So those use a sampler
// that clamps, unless both directions repeat.
bool _HasClampedEdge(int flags)
{
    return (flags & TFUWrap) != TFUWrapRepeat || (flags & TFVWrap) != TFVWrapRepeat;
}

// coordinates for the clamping sampler, which takes care of TF*WrapClamp by itself
vec2 _ClampedCoordinates(vec2 uv, int flags)
{
    int uWrap = flags & TFUWrap;
    int vWrap = flags & TFVWrap;

    if (uWrap == TFUWrapRepeat) uv.x = fract(uv.x);
    else if (uWrap == TFUWrapMirror) uv.x = PingPong(uv.x);
    else if (uWrap == TFUWrapMirrorOnce) uv.x = PingPong(clamp(uv.x, -1.0, 2.0));

    if (vWrap == TFVWrapRepeat) uv.y = fract(uv.y);
    else if (vWrap == TFVWrapMirror) uv.y = PingPong(uv.y);
    else if (vWrap == TFVWrapMirrorOnce) uv.y = PingPong(clamp(uv.y, -1.0, 2.0));

    if ((flags & TFFlipU) != 0) uv.x = 1.0 - uv.x;
    if ((flags & TFFlipV) != 0) uv.y = 1.0 - uv.y;
    return uv;
}

vec4 _SampleAnisotropicGrad(sampler2D anisotropic, sampler2D clamped, vec2 uv, int flags, vec2 ddx, vec2 ddy)
{
    if (!_HasClampedEdge(flags)) return textureGrad(anisotropic, WrapCoordinates(uv, flags, ivec2(1)), ddx, ddy);

    bool repeatU = (flags & TFUWrap) == TFUWrapRepeat;
    bool repeatV = (flags & TFVWrap) == TFVWrapRepeat;
    if (repeatU || repeatV)
    {
        // only one direction repeats, and a sampler can't do both here. so the clamping one is only used where the sampled area
        // reaches the edge that needs it
        vec2 size = vec2(textureSize(anisotropic, 0));
        vec2 reach = (max(length(ddx * size), length(ddy * size)) + 1.0) / size;
        vec2 wrapped = WrapCoordinates(uv, flags, textureSize(anisotropic, 0));
        bool nearEdge = repeatU ? min(wrapped.y, 1.0 - wrapped.y) < reach.y : min(wrapped.x, 1.0 - wrapped.x) < reach.x;
        if (!nearEdge) return textureGrad(anisotropic, wrapped, ddx, ddy);
    }
    return textureGrad(clamped, _ClampedCoordinates(uv, flags), ddx, ddy);
}

// linear textures only use the largest mip, so they don't need a sampler of their own
// fragment() only, use SampleTextureLod in vertex()
vec4 _SampleTexture(sampler2D nearest, sampler2D anisotropic, sampler2D clamped, vec2 uv, int flags)
{
    int filter = flags & TFFilter;
    if (filter == TFFilterLinear)
    {
        return textureLod(anisotropic, WrapCoordinates(uv, flags, textureSize(anisotropic, 0)), 0.0);
    }
    if (filter == TFFilterNearest)
    {
        return texture(nearest, WrapCoordinates(uv, flags, textureSize(nearest, 0)));
    }
    if (!_HasClampedEdge(flags))
    {
        return texture(anisotropic, WrapCoordinates(uv, flags, ivec2(1)));
    }
    return _SampleAnisotropicGrad(anisotropic, clamped, uv, flags, dFdx(uv), dFdy(uv));
}

vec4 _SampleSTTexture(sampler2D nearest, sampler2D anisotropic, sampler2D clamped, vec2 uv, int flags, vec4 st)
{
    return _SampleTexture(nearest, anisotropic, clamped, TransformTex(uv, st), flags);
}

vec3 UnpackScaleNormal(vec4 packednormal, float bumpScale)
{
    //TODO: this is ripped straight from unity, what the fuck does UNITY_NO_DXT5nm do
    #if defined(UNITY_NO_DXT5nm)
        half3 normal = packednormal.xyz * 2 - 1;
        #if (SHADER_TARGET >= 30)
            // SM2.0: instruction count limitation
            // SM2.0: normal scaler is not supported
            normal.xy *= bumpScale;
        #endif
        return normal;
    #else
        packednormal.x *= packednormal.w;

        vec3 normal;
        normal.xy = (packednormal.xy * 2.0 - 1.0);
        normal.xy *= bumpScale;
        normal.z = sqrt(1.0 - clamp(dot(normal.xy, normal.xy), 0.0, 1.0));
        return normal;
    #endif
}

vec3 BlendNormals(vec3 n1, vec3 n2)
{
    return normalize(vec3(n1.xy + n2.xy, n1.z*n2.z));
}

vec4 _SampleTextureLod(sampler2D nearest, sampler2D anisotropic, sampler2D clamped, vec2 uv, int flags, float lod)
{
    int filter = flags & TFFilter;
    if (filter == TFFilterNearest)
    {
        return textureLod(nearest, WrapCoordinates(uv, flags, textureSize(nearest, 0)), 0.0);
    }
    if (filter == TFFilterLinear) lod = 0.0;
    else if ((flags & TFUWrap) != TFUWrapRepeat && (flags & TFVWrap) != TFVWrapRepeat)
    {
        return textureLod(clamped, _ClampedCoordinates(uv, flags), lod);
    }
    return textureLod(anisotropic, WrapCoordinates(uv, flags, max(textureSize(anisotropic, 0) >> ivec2(int(max(lod, 0.0))), ivec2(1))), lod);
}

vec4 _SampleTextureGrad(sampler2D nearest, sampler2D anisotropic, sampler2D clamped, vec2 uv, int flags, vec2 ddx, vec2 ddy)
{
    int filter = flags & TFFilter;
    if (filter == TFFilterLinear)
    {
        return textureLod(anisotropic, WrapCoordinates(uv, flags, textureSize(anisotropic, 0)), 0.0);
    }
    if (filter == TFFilterNearest)
    {
        return textureLod(nearest, WrapCoordinates(uv, flags, textureSize(nearest, 0)), 0.0);
    }
    return _SampleAnisotropicGrad(anisotropic, clamped, uv, flags, ddx, ddy);
}

// unity's SampleTex2Dpolar: applies the ST and picks the smaller derivatives on either side of the angle wrap,
// so the seam where the angle wraps around doesn't drop to the smallest mip. fragment() only
vec4 _SamplePolarTexture(sampler2D nearest, sampler2D anisotropic, sampler2D clamped, vec2 polarUv, int flags, vec4 st)
{
    polarUv = polarUv * st.xy + st.zw;
    vec2 coord1 = vec2(fmod((abs(polarUv.x) + 0.5), 1.0), polarUv.y); // fmod is a macro, keep the parentheses
    vec2 ddx0 = dFdx(polarUv);
    vec2 ddy0 = dFdy(polarUv);
    vec2 ddx1 = dFdx(coord1);
    vec2 ddy1 = dFdy(coord1);
    if (length(ddx1) + length(ddy1) < length(ddx0) + length(ddy0))
    {
        ddx0 = ddx1;
        ddy0 = ddy1;
    }
    return _SampleTextureGrad(nearest, anisotropic, clamped, polarUv, flags, ddx0, ddy0);
}

#define STData(T) \
uniform vec4 _##T##_ST = vec4(1.0,1.0,0.0,0.0);

#define ColorTexture2D(T) \
\
uniform sampler2D _##T##_Nearest : source_color, filter_nearest, repeat_enable; \
uniform sampler2D _##T##_Clamped : source_color, filter_linear_mipmap_anisotropic, repeat_disable; \
uniform sampler2D _##T##_Anisotropic : source_color, filter_linear_mipmap_anisotropic, repeat_enable; \
uniform int _##T##_Flags; \
const bool _##T##_Decoded = true;

#define ColorTexture2DWhite(T) \
\
uniform sampler2D _##T##_Nearest : source_color, filter_nearest, repeat_enable, hint_default_white; \
uniform sampler2D _##T##_Clamped : source_color, filter_linear_mipmap_anisotropic, repeat_disable, hint_default_white; \
uniform sampler2D _##T##_Anisotropic : source_color, filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white; \
uniform int _##T##_Flags; \
const bool _##T##_Decoded = true;

// unity's grey, godot has no such default. the flags are negative without a texture, the shader has to check that
#define ColorTexture2DGrey(T) \
\
uniform sampler2D _##T##_Nearest : source_color, filter_nearest, repeat_enable, hint_default_white; \
uniform sampler2D _##T##_Clamped : source_color, filter_linear_mipmap_anisotropic, repeat_disable, hint_default_white; \
uniform sampler2D _##T##_Anisotropic : source_color, filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white; \
uniform int _##T##_Flags = -1; \
const bool _##T##_Decoded = true;

#define ColorTexture2DBlack(T) \
\
uniform sampler2D _##T##_Nearest : source_color, filter_nearest, repeat_enable, hint_default_black; \
uniform sampler2D _##T##_Clamped : source_color, filter_linear_mipmap_anisotropic, repeat_disable, hint_default_black; \
uniform sampler2D _##T##_Anisotropic : source_color, filter_linear_mipmap_anisotropic, repeat_enable, hint_default_black; \
uniform int _##T##_Flags; \
const bool _##T##_Decoded = true;

#define ColorTexture2DTransparent(T) \
\
uniform sampler2D _##T##_Nearest : source_color, filter_nearest, repeat_enable, hint_default_transparent; \
uniform sampler2D _##T##_Clamped : source_color, filter_linear_mipmap_anisotropic, repeat_disable, hint_default_transparent; \
uniform sampler2D _##T##_Anisotropic : source_color, filter_linear_mipmap_anisotropic, repeat_enable, hint_default_transparent; \
uniform int _##T##_Flags; \
const bool _##T##_Decoded = true;

#define MapTexture2D(T) \
\
uniform sampler2D _##T##_Nearest : filter_nearest, repeat_enable; \
uniform sampler2D _##T##_Clamped : filter_linear_mipmap_anisotropic, repeat_disable; \
uniform sampler2D _##T##_Anisotropic : filter_linear_mipmap_anisotropic, repeat_enable; \
uniform int _##T##_Flags; \
const bool _##T##_Decoded = false;

// normal map that defaults to a flat normal when unbound (unity's "bump"), for shaders that always sample it
#define NormalTexture2D(T) \
\
uniform sampler2D _##T##_Nearest : hint_normal, filter_nearest, repeat_enable; \
uniform sampler2D _##T##_Clamped : hint_normal, filter_linear_mipmap_anisotropic, repeat_disable; \
uniform sampler2D _##T##_Anisotropic : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable; \
uniform int _##T##_Flags; \
const bool _##T##_Decoded = false;

#define MapTexture2DOne(T) \
\
uniform sampler2D _##T##_Nearest : filter_nearest, repeat_enable, hint_default_white; \
uniform sampler2D _##T##_Clamped : filter_linear_mipmap_anisotropic, repeat_disable, hint_default_white; \
uniform sampler2D _##T##_Anisotropic : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white; \
uniform int _##T##_Flags; \
const bool _##T##_Decoded = false;

#define MapTexture2DZero(T) \
\
uniform sampler2D _##T##_Nearest : filter_nearest, repeat_enable, hint_default_transparent; \
uniform sampler2D _##T##_Clamped : filter_linear_mipmap_anisotropic, repeat_disable, hint_default_transparent; \
uniform sampler2D _##T##_Anisotropic : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_transparent; \
uniform int _##T##_Flags; \
const bool _##T##_Decoded = false;

#define SampleSTTexture(T, uv) _ApplyTextureProfile(_SampleSTTexture(_##T##_Nearest, _##T##_Anisotropic, _##T##_Clamped, uv##, _##T##_Flags, _##T##_ST), _##T##_Flags, _##T##_Decoded)
#define SampleSTTextureData(T, data, uv) _ApplyTextureProfile(_SampleSTTexture(_##T##_Nearest, _##T##_Anisotropic, _##T##_Clamped, uv##, _##T##_Flags, _##data##_ST), _##T##_Flags, _##T##_Decoded)
#define SampleTexture(T, uv) _ApplyTextureProfile(_SampleTexture(_##T##_Nearest, _##T##_Anisotropic, _##T##_Clamped, uv##, _##T##_Flags), _##T##_Flags, _##T##_Decoded)
// samples an explicit mip level (unity tex2Dlod), for vertex shaders and UVs with discontinuities
#define SampleTextureLod(T, uv, lod) _ApplyTextureProfile(_SampleTextureLod(_##T##_Nearest, _##T##_Anisotropic, _##T##_Clamped, uv, _##T##_Flags, lod), _##T##_Flags, _##T##_Decoded)
// polar uv from PolarUV(), with the texture's ST applied (unity SampleTex2Dpolar)
#define SamplePolarSTTexture(T, polarUv) _ApplyTextureProfile(_SamplePolarTexture(_##T##_Nearest, _##T##_Anisotropic, _##T##_Clamped, polarUv, _##T##_Flags, _##T##_ST), _##T##_Flags, _##T##_Decoded)
