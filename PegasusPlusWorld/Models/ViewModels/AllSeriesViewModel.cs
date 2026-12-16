using System.Collections.Generic;

namespace PegasusPlusWorld.Models.ViewModels
{
    public class AllSeriesViewModel
    {
        public List<SeriesListItemViewModel> Series { get; set; } = new();
        public string? ErrorMessage { get; set; }
    }

    public class SeriesListItemViewModel
    {
        public int SeriesId { get; set; }
        public string BcNo { get; set; } = string.Empty;
        public string SeriesName { get; set; } = string.Empty;
        public string? BrandName { get; set; }
        public string? CategoryName { get; set; }
        public string? SegmentName { get; set; }
        public string? AgeRange { get; set; }
        public string? FormatName { get; set; }
        public string? OneLineDescription { get; set; }
        public string? FiftyCharHook { get; set; }
        public string? CoverImageUrl { get; set; }
        public int TitleCount { get; set; }

        // Accepts whichever image field name PEMS returns
     
        public string? CoverUrl { get; set; }
        public string? TitlesInSeriesImageUrl { get; set; }
        public string? ImageUrl { get; set; }
        public string? ThumbnailUrl { get; set; }
    }
}