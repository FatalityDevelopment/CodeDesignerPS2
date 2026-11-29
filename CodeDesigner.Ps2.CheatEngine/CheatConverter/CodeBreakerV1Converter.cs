using System.Collections.Generic;

namespace CodeDesigner.Ps2.CheatEngine
{
    /// <summary>
    /// Converter for <b>CodeBreaker PS2 Version 1–6 (CB1)</b> cheat codes.
    /// <para>
    /// <see cref="Encode"/> v1-encrypts each code alone. <see cref="Decode"/> reads raw and v1 codes mixed (and
    /// v7 codes after a beefcode), as cb2util does. The cipher is in <see cref="CodeBreakerCipher"/>.
    /// </para>
    /// </summary>
    public sealed class CodeBreakerV1Converter : ICheatCodeConverter
    {
        /// <inheritdoc/>
        public IReadOnlyList<RawCode> Decode(string input) =>
            CodeBreakerCipher.ParseCodes(CodeBreakerCipher.DecryptList(input));

        /// <inheritdoc/>
        public string Encode(IEnumerable<RawCode> codes) =>
            CodeBreakerCipher.EncryptList(CodeBreakerCipher.FormatCodes(codes), v7: false).TrimEnd();
    }
}
