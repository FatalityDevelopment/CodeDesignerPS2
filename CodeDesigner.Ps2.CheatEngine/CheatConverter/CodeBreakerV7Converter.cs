using System.Collections.Generic;

namespace CodeDesigner.Ps2.CheatEngine
{
    /// <summary>
    /// Converter for <b>CodeBreaker PS2 Version 7+ (CB7)</b> cheat codes.
    /// <para>
    /// <see cref="Encode"/> starts the list with the common key, <c>BEEFC0DE 00000000</c> written v1-encrypted
    /// (<c>B4336FA9 4DFEFB79</c>), and v7-encrypts every code after it, as CodeBreaker 7 and cb2util do.
    /// <see cref="Decode"/> reads raw, v1 and v7 codes mixed, switching to v7 at each beefcode, and leaves the
    /// beefcodes and the lines that only key the cipher out. A <c>"Game title"</c> line starts a game afresh.
    /// The cipher is in <see cref="CodeBreakerCipher"/>.
    /// </para>
    /// </summary>
    public sealed class CodeBreakerV7Converter : ICheatCodeConverter
    {
        /// <inheritdoc/>
        public IReadOnlyList<RawCode> Decode(string input) =>
            CodeBreakerCipher.ParseCodes(CodeBreakerCipher.DecryptList(input));

        /// <inheritdoc/>
        public string Encode(IEnumerable<RawCode> codes) =>
            CodeBreakerCipher.EncryptList(CodeBreakerCipher.FormatCodes(codes), v7: true).TrimEnd();
    }
}
