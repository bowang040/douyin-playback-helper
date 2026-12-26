namespace DouyinPlayback
{
    internal sealed class Labels
    {
        private readonly string language;
        public Labels(string language) { this.language = language; }
        public string Get(string traditional, string simplified, string english)
        {
            return language == "en" ? english : language == "zh-CN" ? simplified : traditional;
        }
    }
}
