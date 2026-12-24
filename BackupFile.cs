using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace QingTime;

// The portable envelope has no dependency on this Windows user. DPAPI is
// used only for the optional local password cache, never for the attachment.
internal static class BackupFile
{
    internal const string Name="私人定制数据库.srdz";
    internal const int Limit=16*1024*1024;
    const int SaltSize=16,NonceSize=12,TagSize=16;
    const int Rounds=600_000;
    static ReadOnlySpan<byte> Stamp=>"SRDZ\x01"u8;
    static int Prefix=>Stamp.Length+SaltSize+NonceSize;
    static int Offset=>Prefix+TagSize;
    static readonly JsonSerializerOptions Format=new(){
        MaxDepth=16,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };
    static byte[] Derive(string password,ReadOnlySpan<byte> salt){
        if(string.IsNullOrWhiteSpace(password)||password.Length is <8 or >128)
            throw new ArgumentException("备份密码应为 8 到 128 个字符。");
        return Rfc2898DeriveBytes.Pbkdf2(password,salt,Rounds,HashAlgorithmName.SHA256,32);
    }
    internal static byte[] Seal(BackupData data,string password)
    {
        data.Validate();
        var plain=JsonSerializer.SerializeToUtf8Bytes(data,Format);
        try{
            if(plain.Length>Limit-Offset)throw new InvalidDataException("数据超过 16 MB，请先整理过大的日程或备忘。");
            var file=new byte[Offset+plain.Length];
            Stamp.CopyTo(file);
            var salt=file.AsSpan(Stamp.Length,SaltSize);
            var nonce=file.AsSpan(Stamp.Length+SaltSize,NonceSize);
            RandomNumberGenerator.Fill(salt);RandomNumberGenerator.Fill(nonce);
            var key=Derive(password,salt);
            try{
                using var aes=new AesGcm(key,TagSize);
                aes.Encrypt(nonce,plain,file.AsSpan(Offset),file.AsSpan(Prefix,TagSize),file.AsSpan(0,Prefix));
                return file;
            }finally{CryptographicOperations.ZeroMemory(key);}
        }finally{CryptographicOperations.ZeroMemory(plain);}
    }
    internal static BackupData Open(ReadOnlySpan<byte> file,string password)
    {
        if(file.Length<=Offset||file.Length>Limit||!file.StartsWith(Stamp))
            throw new InvalidDataException("请选择有效的私人定制数据库文件，或检查备份版本。");
        var key=Derive(password,file.Slice(Stamp.Length,SaltSize));
        var plain=new byte[file.Length-Offset];
        try{
            using var aes=new AesGcm(key,TagSize);
            aes.Decrypt(file.Slice(Stamp.Length+SaltSize,NonceSize),file[Offset..],file.Slice(Prefix,TagSize),plain,file[..Prefix]);
            var data=JsonSerializer.Deserialize<BackupData>(plain,Format)??throw new InvalidDataException("数据库缺少内容。");
            data.Validate();
            return data;
        }catch(CryptographicException){throw new InvalidDataException("密码不正确或文件已损坏，原数据未改动。");}
        catch(JsonException){throw new InvalidDataException("备份格式不兼容或内容不完整。");}
        finally{CryptographicOperations.ZeroMemory(key);CryptographicOperations.ZeroMemory(plain);}
    }
    internal static BackupData Read(string path,string password){
        using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(input.Length<=Offset||input.Length>Limit)throw new InvalidDataException("文件为空、过大或不完整。");
        var bytes=new byte[(int)input.Length];
        input.ReadExactly(bytes);
        return Open(bytes,password);
    }
    internal static string RollbackPath=>Path.Combine(Disk.Root,"恢复前备份");
    internal static string SaveRollback(string folder,BackupData data,string password)
    {
        var blob=Seal(data,password);
        Directory.CreateDirectory(folder);
        var name=$"私人定制数据库-{data.Created:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}.srdz";
        var path=Path.Combine(folder,name);
        using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            file.Write(blob);file.Flush(true);
        }
        // Never commit a replacement until the original can be read back.
        using var verify=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(verify.Length!=blob.Length)throw new IOException("恢复前备份未能写入。");
        var read=new byte[blob.Length];verify.ReadExactly(read);
        if(!blob.AsSpan().SequenceEqual(read))throw new IOException("恢复前备份校验失败。");
        return path;
    }
    internal static string Remember(string password){
        var bytes=Encoding.UTF8.GetBytes(password);
        try{return Convert.ToBase64String(ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser));}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    internal static string Recall(string secret){
        var bytes=ProtectedData.Unprotect(Convert.FromBase64String(secret),null,DataProtectionScope.CurrentUser);
        try{return Encoding.UTF8.GetString(bytes);}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
}
