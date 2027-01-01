using SPICA.Serialization.Attributes;

using System.Collections.Generic;

namespace SPICA.Formats.CtrH3D.Animation
{
    /// <summary>Pocky: quale immagine mostrare, col suo elenco accanto invece che nell'animazione.</summary>
    public class H3DAnimTexture : H3DAnimFloat
    {
        [Ignore] public readonly List<string> Names = new List<string>();
    }
}
