namespace DshScreenKit
{
    internal sealed class HistoryEntry
    {
        public string Id = "";
        public string Title = "";
        public string Source = "";
        public string Translation = "";
        public string TargetChoice = "auto";
        public string TargetCode = "";
        public string TargetLabel = "";
        public string Route = "";
        public string ResolvedTarget { get { return string.IsNullOrEmpty(TargetCode) ? TargetChoice : TargetCode; } }
        public long UpdatedAt;

        public HistoryEntry Clone()
        {
            HistoryEntry e = new HistoryEntry();
            e.Id = Id; e.Title = Title; e.Source = Source; e.Translation = Translation;
            e.TargetChoice = TargetChoice; e.TargetCode = TargetCode; e.TargetLabel = TargetLabel; e.Route = Route;
            e.UpdatedAt = UpdatedAt;
            return e;
        }
    }
}
