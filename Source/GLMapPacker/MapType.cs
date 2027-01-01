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
	ORM,
	// The studio's own maps; see CustomMaps.
	User0, User1, User2, User3, User4, User5, User6, User7
}
