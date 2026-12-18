using System;
using System.Collections.Generic;
namespace PegasusPlusWorld.Models.ViewModels
{
    public class SeriesMarketingViewModel
    {
        public int SeriesId { get; set; }
        public string BcNo { get; set; } = string.Empty;
        public string SeriesName { get; set; } = string.Empty;
        public string? ShopifyLink { get; set; }

        // Master Info
        public string? BrandName { get; set; }
        public string? BrandColor { get; set; }
        public string? CategoryName { get; set; }
        public string? SegmentName { get; set; }
        public string? FormatName { get; set; }
        public string? PackagingName { get; set; }
        public string? LanguageName { get; set; }
        public string? AgeRange { get; set; }
        public string? Audience { get; set; }
        public string? DistributionRights { get; set; }
        public string? CountryOfManufacture { get; set; }
        public string? Edition { get; set; }
        public string? UsPubDate { get; set; }
        public string? RowReleaseDate { get; set; }
        public List<string> Authors { get; set; } = new();
        public List<string> SubCategories { get; set; } = new();
        public List<string> BisacCodes { get; set; } = new();
        public List<string> CustomerProfiles { get; set; } = new();
        public List<string> Keywords { get; set; } = new();

        public string? BrandLogoUrl { get; set; }

        // Series Marketing Content
        public string? FiftyCharHook { get; set; }
        public string? OneLineDescription { get; set; }
        public string? AboutSeries { get; set; }
        public string? ConceptBrief { get; set; }
        public string? SalesHighlight { get; set; }
        public string? WhyParentsLikeIt { get; set; }
        public string? WhyChildrenLikeIt { get; set; }
        public string? WhyWouldItSell { get; set; }
        public string? EditorialSpecials { get; set; }
        public string? NoveltyInfo { get; set; }
        public string? SafetyAndUsageInstructions { get; set; }
        public string? AwardsAndMilestones { get; set; }

        // Series Visuals & Trailer
        public string? TitlesInSeriesImageUrl { get; set; }
        public string? SeriesTrailerUrl { get; set; }
        public bool IsSeriesTrailerYouTube { get; set; }
        public List<SeriesMarketingAssetItem> SeriesAssets { get; set; } = new();

        // Titles
        public List<SeriesMarketingTitleItem> Titles { get; set; } = new();
    }

    public class SeriesMarketingAssetItem
    {
        public string Category { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
    }

    public class SeriesMarketingVideoItem
    {
        public string AssetType { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public bool IsYouTube { get; set; }
    }

    public class SeriesMarketingTitleItem
    {
        public int TitleId { get; set; }
        public string TitleName { get; set; } = string.Empty;
        public string? Subtitle { get; set; }
        public string? ISBN { get; set; }
        public string? Edition { get; set; }
        public string? PublishingDate { get; set; }
        public string? UsPubDate { get; set; }
        public bool IsBook { get; set; }
        public bool IsFeatureTitle { get; set; }

        // Specs & Pricing
        public string? Language { get; set; }
        public string? Packaging { get; set; }
        public string? AgeRange { get; set; }
        public int? Pages { get; set; }
        public string? SizeMm { get; set; }
        public string? SizeInch { get; set; }
        public decimal? Weight { get; set; }
        public int? CartonQty { get; set; }
        public string? Inclusions { get; set; }
        public string? CountryOfOrigin { get; set; }
        public string? GstHsn { get; set; }
        public decimal? PriceInr { get; set; }
        public decimal? PriceUsd { get; set; }
        public decimal? PriceUk { get; set; }
        public decimal? PriceCad { get; set; }

        // Content
        public List<string> Authors { get; set; } = new();
        public List<string> Keywords { get; set; } = new();
        public string? FiftyCharHook { get; set; }
        public string? OneLineDescription { get; set; }
        public string? ShortDescription { get; set; }
        public string? LongDescription { get; set; }
        public string? WhyChildrenLikeIt { get; set; }
        public string? SafetyAndUsageInstructions { get; set; }

        // Assets & Videos
        public string? CoverUrl { get; set; }
        public List<SeriesMarketingAssetItem> Assets { get; set; } = new();
        public List<SeriesMarketingVideoItem> Videos { get; set; } = new();
    }
}



