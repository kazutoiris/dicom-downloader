namespace DicomDownloader.Institutions;

public static class InstitutionRegistry
{
    public static IReadOnlyList<InstitutionClient> CreateAll() => [new Zy91Client()];
}