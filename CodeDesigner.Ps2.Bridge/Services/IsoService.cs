using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CodeDesigner.Ps2.IsoManager;

namespace CodeDesigner.Ps2.Bridge.Services
{
    internal sealed class IsoService : ICommandService
    {
        private readonly IBridgeContext _ctx;
        public IsoService(IBridgeContext ctx) => _ctx = ctx;

        public void Register(CommandRegistry reg)
        {
            reg.Add(c => HandleIsoListFiles(c.IsoPath),                                   "ISO_LIST_FILES");
            reg.Add(c => HandleIsoReadFile(c.IsoPath, c.FilePath, c.OutputPath),          "ISO_READ_FILE");
            reg.Add(c => HandleIsoGetInfo(c.IsoPath),                                     "ISO_GET_INFO");
            reg.Add(c => HandleListDiscElfs(c.IsoPath),                                   "LISTDISCELFS");
            reg.Add(c => HandleRecompile(c.IsoPath, c.ElfName, c.OutputDirectory),        "RECOMPILE");
        }

        /// <summary>
        /// Open a disc-image stream from either a plain ISO/BIN path or a ZIP
        /// archive.
        /// </summary>
        private static Stream OpenDiscStream(string path)
        {
            if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var archive = ZipFile.OpenRead(path);
                var entry = archive.Entries.FirstOrDefault(e =>
                    e.Name.EndsWith(".iso", StringComparison.OrdinalIgnoreCase) ||
                    e.Name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase));

                if (entry == null)
                    throw new InvalidOperationException("No ISO or BIN disc image found inside the ZIP archive.");
                if (entry.Length > (long)int.MaxValue)
                    throw new InvalidOperationException($"Disc image inside ZIP is too large ({entry.Length / 1_048_576.0:F0} MB). Extract the ISO to disk and select it directly.");

                var ms = new MemoryStream((int)entry.Length);
                using (var entryStream = entry.Open())
                    entryStream.CopyTo(ms);
                ms.Position = 0;
                return ms;
            }
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        private string HandleIsoListFiles(string? isoPath)
        {
            if (string.IsNullOrWhiteSpace(isoPath))
                return Responses.Error("IsoPath is required for ISO_LIST_FILES");
            if (!File.Exists(isoPath))
                return Responses.Error($"ISO file not found: {isoPath}");
            try
            {
                using var stream = OpenDiscStream(isoPath);
                var iso = new Ps2IsoImage();
                iso.LoadFromStream(stream);

                var files = iso.EnumerateFiles()
                    .Select(f => new IsoFileEntryInfo
                    {
                        DiscPath = f.DiscPath,
                        Name = f.Entry.Name,
                        Lba = f.Entry.Lba,
                        Size = f.Entry.Size,
                        IsDirectory = f.Entry.IsDirectory,
                    })
                    .ToList();

                var resp = new CommandResponse
                {
                    Success = true,
                    Command = "ISO_LIST_FILES",
                    Message = $"Found {files.Count} file(s) and directories on disc.",
                    IsoFiles = files,
                };
                return JsonSerializer.Serialize(resp);
            }
            catch (Exception ex)
            {
                return Responses.Error($"ISO_LIST_FILES error: {ex.Message}");
            }
        }

        private string HandleIsoReadFile(string? isoPath, string? filePath, string? outputPath)
        {
            if (string.IsNullOrWhiteSpace(isoPath))
                return Responses.Error("IsoPath is required for ISO_READ_FILE");
            if (string.IsNullOrWhiteSpace(filePath))
                return Responses.Error("FilePath is required for ISO_READ_FILE");
            if (!File.Exists(isoPath))
                return Responses.Error($"ISO file not found: {isoPath}");
            try
            {
                using var stream = OpenDiscStream(isoPath);
                var iso = new Ps2IsoImage();
                iso.LoadFromStream(stream);

                var entry = iso.FindFile(filePath);
                if (entry == null)
                    return Responses.Error($"File not found on disc: {filePath}");

                if (entry.Value.IsDirectory)
                    return Responses.Error($"Cannot read directory as file: {filePath}");

                byte[] fileData = iso.ReadFile(entry.Value);

                // If outputPath is specified, write the file to disk
                if (!string.IsNullOrWhiteSpace(outputPath))
                {
                    string? dir = Path.GetDirectoryName(outputPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    File.WriteAllBytes(outputPath, fileData);

                    return JsonSerializer.Serialize(new CommandResponse
                    {
                        Success = true,
                        Command = "ISO_READ_FILE",
                        Message = $"Extracted '{filePath}' ({fileData.Length} bytes) to {outputPath}",
                        Data = outputPath,
                    });
                }

                // Otherwise, return the data as base64
                string base64Data = Convert.ToBase64String(fileData);
                return JsonSerializer.Serialize(new CommandResponse
                {
                    Success = true,
                    Command = "ISO_READ_FILE",
                    Message = $"Read '{filePath}' ({fileData.Length} bytes)",
                    Data = base64Data,
                });
            }
            catch (Exception ex)
            {
                return Responses.Error($"ISO_READ_FILE error: {ex.Message}");
            }
        }

        private string HandleIsoGetInfo(string? isoPath)
        {
            if (string.IsNullOrWhiteSpace(isoPath))
                return Responses.Error("IsoPath is required for ISO_GET_INFO");
            if (!File.Exists(isoPath))
                return Responses.Error($"ISO file not found: {isoPath}");
            try
            {
                using var stream = OpenDiscStream(isoPath);
                var iso = new Ps2IsoImage();
                iso.LoadFromStream(stream);

                var sb = new StringBuilder();
                sb.AppendLine($"ISO Image: {Path.GetFileName(isoPath)}");
                sb.AppendLine($"Format: {(iso.IsRawImage ? "Raw BIN/CUE (2352 bytes/sector)" : "Cooked ISO-9660 (2048 bytes/sector)")}");
                sb.AppendLine($"Total Sectors: {iso.SectorCount:N0}");
                sb.AppendLine($"Total Size: {(iso.IsRawImage ? iso.SectorCount * 2352 : iso.SectorCount * 2048) / (1024 * 1024):N0} MB");

                // Try to read SYSTEM.CNF and get boot info
                string? bootElf = null;
                var cnfEntry = iso.FindFile("SYSTEM.CNF");
                if (cnfEntry != null)
                {
                    byte[] cnfBytes = iso.ReadFile(cnfEntry.Value);
                    string cnfText = Encoding.Latin1.GetString(cnfBytes);
                    bootElf = SystemCnfParser.ParseBoot2(cnfText);
                    if (!string.IsNullOrEmpty(bootElf))
                    {
                        sb.AppendLine($"Boot ELF: {bootElf}");
                    }
                }

                var resp = new CommandResponse
                {
                    Success = true,
                    Command = "ISO_GET_INFO",
                    Message = sb.ToString().TrimEnd(),
                    IsoSectorCount = iso.SectorCount,
                    IsoIsRawImage = iso.IsRawImage,
                    BootElf = bootElf,
                };
                return JsonSerializer.Serialize(resp);
            }
            catch (Exception ex)
            {
                return Responses.Error($"ISO_GET_INFO error: {ex.Message}");
            }
        }

        /// <summary>
        /// The boot ELF's file name from SYSTEM.CNF's BOOT2 line (<c>cdrom0:\SLUS_123.45;1</c>
        /// gives <c>SLUS_123.45</c>), or null without one.
        /// </summary>
        private static string? BootElfName(Ps2IsoImage iso)
        {
            var cnfEntry = iso.FindFile("SYSTEM.CNF");
            if (cnfEntry == null) return null;
            string? rawBoot = SystemCnfParser.ParseBoot2(Encoding.Latin1.GetString(iso.ReadFile(cnfEntry.Value)));
            if (rawBoot == null) return null;
            int slash = rawBoot.LastIndexOfAny(new[] { '/', '\\' });
            string name = slash >= 0 ? rawBoot[(slash + 1)..] : rawBoot;
            int semi = name.IndexOf(';');
            return semi >= 0 ? name[..semi] : name;
        }

        private static readonly Regex DiscIdPattern = new(@"^[A-Z]{4}_\d{3}\.\d{2}$", RegexOptions.IgnoreCase);

        /// <summary>
        /// LISTDISCELFS: the ELF and IRX files on a disc (and the disc-ID-named boot
        /// executable), the boot ELF first, for the Recompile tab.
        /// </summary>
        private string HandleListDiscElfs(string? isoPath)
        {
            if (string.IsNullOrWhiteSpace(isoPath))
                return Responses.Error("IsoPath is required.");
            if (!File.Exists(isoPath))
                return Responses.Error($"ISO file not found: {isoPath}");

            try
            {
                using var stream = OpenDiscStream(isoPath);
                var iso = new Ps2IsoImage();
                iso.LoadFromStream(stream);
                string? bootElfName = BootElfName(iso);

                var elfFiles = new List<DiscElfEntry>();
                foreach (var (discPath, entry) in iso.EnumerateFiles())
                {
                    int semi = entry.Name.IndexOf(';');
                    string cleanName = semi >= 0 ? entry.Name[..semi] : entry.Name;
                    string ext = Path.GetExtension(cleanName).ToUpperInvariant();
                    if (ext != ".ELF" && ext != ".IRX" && !DiscIdPattern.IsMatch(cleanName)) continue;

                    bool isBootElf = bootElfName != null &&
                        cleanName.Equals(bootElfName, StringComparison.OrdinalIgnoreCase);
                    elfFiles.Add(new DiscElfEntry { Path = discPath, Name = cleanName, Size = entry.Size, IsBootElf = isBootElf });
                }

                elfFiles.Sort((a, b) =>
                {
                    if (a.IsBootElf != b.IsBootElf) return a.IsBootElf ? -1 : 1;
                    return string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
                });

                return JsonSerializer.Serialize(new CommandResponse
                {
                    Success  = true,
                    Message  = $"Found {elfFiles.Count} ELF/IRX file(s).",
                    ElfFiles = elfFiles,
                    BootElf  = bootElfName,
                });
            }
            catch (Exception ex)
            {
                return Responses.Error($"LISTDISCELFS failed: {ex.Message}");
            }
        }

        /// <summary>
        /// RECOMPILE: statically recompiles an ELF from a disc (the boot ELF when none is
        /// named) to C++ in <paramref name="outputDirectory"/> (default <c>recomp_out</c>).
        /// </summary>
        private string HandleRecompile(string? isoPath, string? elfName, string? outputDirectory)
        {
            if (string.IsNullOrWhiteSpace(isoPath))
                return Responses.Error("IsoPath is required.");
            if (!File.Exists(isoPath))
                return Responses.Error($"ISO file not found: {isoPath}");

            try
            {
                using var stream = OpenDiscStream(isoPath);
                var iso = new Ps2IsoImage();
                iso.LoadFromStream(stream);

                string resolvedElfName = elfName?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(resolvedElfName))
                {
                    if (iso.FindFile("SYSTEM.CNF") == null)
                        return Responses.Error("SYSTEM.CNF not found on disc.");
                    resolvedElfName = BootElfName(iso) ?? string.Empty;
                    if (string.IsNullOrEmpty(resolvedElfName))
                        return Responses.Error("BOOT2 entry not found in SYSTEM.CNF.");
                }

                var entry = iso.FindFile(resolvedElfName);
                if (entry == null)
                    return Responses.Error($"ELF not found on disc: {resolvedElfName}");

                byte[] elfData = iso.ReadFile(entry.Value);
                if (elfData.Length == 0)
                    return Responses.Error($"ELF is empty: {resolvedElfName}");

                string outDir = string.IsNullOrWhiteSpace(outputDirectory) ? "recomp_out" : outputDirectory;
                var cfg = new CodeDesigner.Ps2.Recompiler.RecompilerConfig
                {
                    OutputDirectory  = outDir,
                    SingleFileOutput = true,
                    PatchSyscalls    = true,
                    PatchCache       = true,
                };
                var result = new CodeDesigner.Ps2.Recompiler.Ps2StaticRecompiler(cfg).Recompile(elfData.AsSpan(), _ => { });

                return JsonSerializer.Serialize(new CommandResponse
                {
                    Success       = true,
                    Message       = $"Recompiled {result.Functions.Count} function(s) into {outDir}.",
                    FunctionCount = result.Functions.Count,
                    WrittenFiles  = result.WrittenFiles,
                    BootElf       = resolvedElfName,
                });
            }
            catch (Exception ex)
            {
                return Responses.Error($"RECOMPILE failed: {ex.Message}");
            }
        }
    }
}
