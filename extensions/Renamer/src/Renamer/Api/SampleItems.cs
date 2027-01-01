using Renamer.Planner;

namespace Renamer.Api;

// Each sample has a value for every token its kind can have. A token that is still empty in the preview is then
// one the kind never has, or one that the user's settings leave out.
public static class SampleItems
{
    private static readonly (int Id, string Name)[] ParentStudios = [(3, "Acme Media")];

    public static IReadOnlyList<RenamerEntity> All { get; } =
    [
        new RenamerEntity(
            EntityId: 1,
            RenamerFileKind.Video,
            Title: "The Example",
            Code: "ACM-042",
            StudioName: "Acme Studios",
            Date: new DateOnly(2021, 3, 14),
            Organized: true,
            Performers: [new(1, "Jane Doe", "Female"), new(2, "John Roe", "Male")],
            TagRefs: [(1, "4k"), (2, "demo")],
            Files:
            [
                File(RenamerFileKind.Video, "the.example.2021.WEBRip.mp4") with
                {
                    Width = 3840,
                    Height = 2160,
                    Duration = 5025,
                    VideoCodec = "h264",
                    AudioCodec = "aac",
                    FrameRate = 60,
                    BitRate = 12_000_000,
                },
            ],
            ParentStudios: ParentStudios,
            Director: "Alex Poe"),

        new RenamerEntity(
            EntityId: 2,
            RenamerFileKind.Image,
            Title: "Sunset",
            Code: "ACM-108",
            StudioName: "Acme Studios",
            Date: new DateOnly(2022, 7, 1),
            Organized: true,
            Performers: [new(1, "Jane Doe", "Female")],
            TagRefs: [(3, "landscape")],
            Files: [File(RenamerFileKind.Image, "IMG_4821.jpg") with { Width = 6000, Height = 4000 }],
            ParentStudios: ParentStudios),

        new RenamerEntity(
            EntityId: 3,
            RenamerFileKind.Audio,
            Title: "Track One",
            Code: "ACR-007",
            StudioName: "Acme Records",
            Date: new DateOnly(2020, 1, 9),
            Organized: true,
            Performers: [new(3, "The Band", Gender: null)],
            TagRefs: [(4, "live")],
            Files:
            [
                File(RenamerFileKind.Audio, "track01.flac") with
                {
                    Duration = 210,
                    AudioCodec = "flac",
                    BitRate = 950_000,
                },
            ],
            ParentStudios: ParentStudios),

        new RenamerEntity(
            EntityId: 4,
            RenamerFileKind.Text,
            Title: "Field Notes",
            Code: "ACP-015",
            StudioName: "Acme Press",
            Date: new DateOnly(2023, 11, 5),
            Organized: true,
            Performers: [new(1, "Jane Doe", "Female")],
            TagRefs: [(5, "interview")],
            Files: [File(RenamerFileKind.Text, "notes_final_v2.pdf")],
            ParentStudios: ParentStudios),
    ];

    private static RenamerFile File(RenamerFileKind kind, string basename)
        => new(FileId: 1, kind, basename, ParentFolderId: 1, ParentFolderPath: string.Empty);
}
