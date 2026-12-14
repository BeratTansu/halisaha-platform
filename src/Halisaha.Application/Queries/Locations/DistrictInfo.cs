namespace Halisaha.Application.Queries.Locations;

/// <summary>Bir ilçe ve ili (Dilim 27: müsaitlikte seçilen ilçeler profil ilinden olmalı, şeritte adlarıyla gösterilir).</summary>
public sealed record DistrictInfo(int Id, string Name, int ProvinceId);
