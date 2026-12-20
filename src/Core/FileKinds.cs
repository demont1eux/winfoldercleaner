using System;
using System.Collections.Generic;
using System.Drawing;

namespace WinFolderCleanerApp
{
    // v4: agrupa arquivos por tipo (vídeos, imagens, jogos...) para a barra "o que ocupa espaço" da aba Armazenamento.
    // Ideia de mostrar o uso por tipo vem do WinDirStat; a lista de extensões é própria.
    public static class FileKinds
    {
        public static readonly string[] Names = { "Vídeos", "Imagens", "Áudio", "Documentos", "Compactados", "Programas", "Jogos e dados", "Código", "Outros" };
        // v4.0.1: tons pastel, suaves e distintos entre si (vídeos, imagens, áudio, documentos, compactados, programas, jogos, código, outros)
        public static readonly Color[] Colors = {
            Color.FromArgb(156, 134, 208), Color.FromArgb(224, 144, 160), Color.FromArgb(232, 184, 108),
            Color.FromArgb(118, 170, 228), Color.FromArgb(232, 152, 110), Color.FromArgb(112, 190, 146),
            Color.FromArgb(102, 190, 190), Color.FromArgb(182, 200, 112), Color.FromArgb(132, 142, 160) };
        // para colorir pastas por posição (a maior primeiro); a última cor (rocha) fica para "outros"
        public static Color Pigment(int i) { return Colors[((i % 8) + 8) % 8]; }
        public static int Count { get { return Names.Length; } }
        public const int Other = 8;

        static readonly Dictionary<string, int> map = Build();

        static Dictionary<string, int> Build()
        {
            Dictionary<string, int> m = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Add(m, 0, "mp4 mkv avi mov wmv flv webm m4v mpg mpeg ts m2ts vob 3gp");
            Add(m, 1, "jpg jpeg png gif bmp webp tif tiff heic heif raw cr2 nef arw dng psd ai svg ico xcf");
            Add(m, 2, "mp3 wav flac aac ogg m4a wma opus mid midi aiff");
            Add(m, 3, "pdf doc docx xls xlsx ppt pptx odt ods odp txt rtf md csv epub mobi djvu");
            Add(m, 4, "zip rar 7z tar gz bz2 xz iso img wim cab tgz zst vhd vhdx vmdk");
            Add(m, 5, "exe dll msi sys drv ocx msix appx apk bat cmd");
            Add(m, 6, "pak bsp vpk pck upk assets resource resS unity3d bundle dat bin db sqlite sqlite3 ldb sst blob cache pack wad forge arc bank fsb");
            Add(m, 7, "cs js ts jsx tsx py java cpp c h hpp go rs php rb html css json xml yml yaml toml lua sh ps1 sql log map pdb obj o class lib");
            return m;
        }

        static void Add(Dictionary<string, int> m, int kind, string exts)
        {
            foreach (string e in exts.Split(' ')) if (e != "" && !m.ContainsKey(e)) m[e] = kind;
        }

        // índice da categoria pelo nome do arquivo
        public static int Of(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return Other;
            int dot = fileName.LastIndexOf('.');
            if (dot < 0 || dot >= fileName.Length - 1) return Other;
            int k;
            return map.TryGetValue(fileName.Substring(dot + 1), out k) ? k : Other;
        }
    }
}
