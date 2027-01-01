using SPICA.Serialization;
using SPICA.Serialization.Attributes;

using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SPICA.Formats.CtrGfx.Animation
{
    /// <summary>
    /// Pocky: immagini che si danno il cambio. Una curva a scatti dice quale, e dietro c'è l'elenco: ogni voce è un riferimento TXOB,
    /// col nome dell'immagine a +0x18. Si legge soltanto.
    /// </summary>
    public class GfxAnimTexture : ICustomSerialization
    {
        private const int NameAt = 0x18;

        [Ignore] private GfxFloatKeyFrameGroup _Value = new GfxFloatKeyFrameGroup();
        [Ignore] public readonly List<string> Names = new List<string>();

        public GfxFloatKeyFrameGroup Value => _Value;

        void ICustomSerialization.Deserialize(BinaryDeserializer Deserializer)
        {
            Stream Base = Deserializer.BaseStream;
            long Position = Base.Position;

            GfxAnimVector.SetVector(Deserializer, ref _Value);

            Base.Seek(Position + 4, SeekOrigin.Begin);
            int Count = Deserializer.Reader.ReadInt32();
            long List = Deserializer.ReadPointer();

            for (int Index = 0; Index < Count; Index++)
            {
                Base.Seek(List + Index * 4, SeekOrigin.Begin);
                Base.Seek(Deserializer.ReadPointer() + NameAt, SeekOrigin.Begin);
                Base.Seek(Deserializer.ReadPointer(), SeekOrigin.Begin);

                StringBuilder Name = new StringBuilder();
                for (int Letter; (Letter = Base.ReadByte()) > 0;) Name.Append((char)Letter);
                Names.Add(Name.ToString());
            }
        }

        bool ICustomSerialization.Serialize(BinarySerializer Serializer) => throw new System.NotSupportedException();
    }
}
