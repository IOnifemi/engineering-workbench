using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;

public static class ProjectFile {
    const string Prefix="{\"format\":\"EWP-4\",\"sha256\":\"";
    const string Separator="\",\"payload\":";
    const int Limit=24000000;
    static readonly Encoding Utf8=new UTF8Encoding(false,true);
    static string Digest(string payload){
        using(var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(Utf8.GetBytes(payload))).Replace("-","");
    }
    public static string Pack(string json){
        var result=Prefix+Digest(json)+Separator+json+"}";
        if(Utf8.GetByteCount(result)>Limit)throw new InvalidDataException("Project exceeds the 24 MB limit.");
        return result;
    }
    public static string Unpack(string input,out bool legacy){
        if(String.IsNullOrWhiteSpace(input) || Utf8.GetByteCount(input)>Limit)
            throw new InvalidDataException("Empty or oversized project.");
        legacy=!input.StartsWith(Prefix,StringComparison.Ordinal) && !input.StartsWith(Prefix.Replace("EWP-4","EWP-3"),StringComparison.Ordinal) && !input.StartsWith(Prefix.Replace("EWP-4","EWP-2"),StringComparison.Ordinal);
        if(legacy){
            if(!input.TrimStart().StartsWith("{") || input.Contains("\"payload\":") || input.Contains("\"format\":\"EWP-"))
                throw new InvalidDataException("Unsupported or damaged project header.");
            return input;
        }
        int end=Prefix.Length+64;
        int start=end+Separator.Length;
        if(input.Length<=start+1 || input.Substring(end,Separator.Length)!=Separator || input[input.Length-1]!='}')
            throw new InvalidDataException("Incomplete project. Try File > Restore saved backup.");
        string body=input.Substring(start,input.Length-start-1);
        if(Digest(body)!=input.Substring(Prefix.Length,64))
            throw new InvalidDataException("Project checksum mismatch. Open a known good backup or recovery copy.");
        return body;
    }
}
