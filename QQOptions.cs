using System.Security.Cryptography;
using System.Text;


namespace QingTime;
public sealed class QQOptions
{
    public string Address {get;set;}="";
    public string Secret {get;set;}="";
    public string Read()
    {
        var bytes=ProtectedData.Unprotect(Convert.FromBase64String(Secret),null,DataProtectionScope.CurrentUser);
        try{return Encoding.UTF8.GetString(bytes);}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    public static QQOptions For(string address,string code)
    {
        var bytes=Encoding.UTF8.GetBytes(code);
        try{return new(){Address=address,Secret=Convert.ToBase64String(ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser))};}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    public bool AppliesTo(string address)=>Secret.Length!=0&&string.Equals(address.Trim(),Address,StringComparison.OrdinalIgnoreCase);
}
