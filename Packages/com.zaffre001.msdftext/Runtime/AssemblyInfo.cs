using System.Runtime.CompilerServices;

// The baker reads the layout tables of a font with the same code that shapes text. The tests of this repository check the shaping on its own
[assembly: InternalsVisibleTo("Zaffre.MsdfText.Editor")]
[assembly: InternalsVisibleTo("Tests")]
