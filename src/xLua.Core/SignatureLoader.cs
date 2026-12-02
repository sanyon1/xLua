#if !UNITY_WSA || UNITY_EDITOR
using System.Security.Cryptography;
#else
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.Core;
#endif
using System;

namespace XLua
{
    // Checks that the Lua code another loader found was signed with the private key that matches
    // publicKey, so code changed after it was signed is refused. It does not know where the code is
    // stored: it asks the loader it wraps, then checks what it got.
    //
    //     env.AddLoader(new SignatureLoader(publicKey, new MyAssetLoader()));
    //
    // The code carries its signature in front: 128 bytes, an RSA signature of the SHA1 of the rest
    // (src/xLua.Tools.KeyPairsGen makes the keys, src/xLua.Tools.FileSignature signs the files; see
    // Doc/signature.md). Code without a valid signature throws InvalidProgramException.
    public class SignatureLoader : ILuaLoader
    {
        private readonly ILuaLoader loader;
#if !UNITY_WSA || UNITY_EDITOR
        RSACryptoServiceProvider rsa;
        SHA1 sha;
#else
        AsymmetricKeyAlgorithmProvider rsa;
        CryptographicKey key;
#endif

        public SignatureLoader(string publicKey, ILuaLoader loader)
        {
            if (loader == null)
            {
                throw new ArgumentNullException("loader");
            }
#if !UNITY_WSA || UNITY_EDITOR
            rsa = new RSACryptoServiceProvider();
            rsa.ImportCspBlob(Convert.FromBase64String(publicKey));
            sha = new SHA1CryptoServiceProvider();
#else
            rsa = AsymmetricKeyAlgorithmProvider.OpenAlgorithm(AsymmetricAlgorithmNames.RsaSignPkcs1Sha1);
            key = rsa.ImportPublicKey(CryptographicBuffer.DecodeFromBase64String(publicKey), CryptographicPublicKeyBlobType.Capi1PublicKey);
#endif
            this.loader = loader;
        }

        public bool TryLoad(string moduleName, out byte[] chunk, out string chunkName)
        {
            byte[] data;
            chunk = null;
            if (!loader.TryLoad(moduleName, out data, out chunkName))
            {
                return false;
            }
            string name = chunkName ?? moduleName;
            if (data == null || data.Length < 128)
            {
                throw new InvalidProgramException(name + " length less than 128!");
            }

            byte[] sig = new byte[128];
            byte[] filecontent = new byte[data.Length - 128];
            Array.Copy(data, sig, 128);
            Array.Copy(data, 128, filecontent, 0, filecontent.Length);

#if !UNITY_WSA || UNITY_EDITOR
            if (!rsa.VerifyData(filecontent, sha, sig))
            {
                throw new InvalidProgramException(name + " has invalid signature!");
            }
#else
            if (!CryptographicEngine.VerifySignature(key, CryptographicBuffer.CreateFromByteArray(filecontent), CryptographicBuffer.CreateFromByteArray(sig)))
            {
                throw new InvalidProgramException(name + " has invalid signature!");
            }
#endif
            chunk = filecontent;
            return true;
        }
    }
}
