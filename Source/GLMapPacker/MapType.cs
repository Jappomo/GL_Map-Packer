namespace GLMapPacker;

public enum MapType
{
	Albedo,
	Roughness,
	Metallic,
	Normal,
	AO,
	Opacity,
	Emission,
	// Packed AO (R), Roughness (G), Metallic (B). Blender only; replaces those three slots.
	ORM
}
