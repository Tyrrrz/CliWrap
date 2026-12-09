namespace CliWrap.Utils.Extensions;

internal static class StringExtensions
{
    extension(string str)
    {
        public string Unquote() =>
            str.Length >= 2 && str[0] == '"' && str[^1] == '"' ? str[1..^1] : str;
    }
}
