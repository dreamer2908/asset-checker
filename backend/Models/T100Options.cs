namespace AssetChecker.Models
{
    public class T100Options
    {
        public int Enterprise { get; set; } = 100;
        public string Company { get; set; } = "P206";
        public string Language { get; set; } = "vi_VN";
        public string FallbackLanguage { get; set; } = "zh_TW";
        public string LocationCategoryCode { get; set; } = "3900";
        public string LocationCodePrefix { get; set; } = string.Empty;
        public string DepartmentCodePrefix { get; set; } = string.Empty;
    }
}
