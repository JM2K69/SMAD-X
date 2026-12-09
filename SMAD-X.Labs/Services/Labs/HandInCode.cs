using System;

namespace SMADX.Services.Labs
{
    /// <summary>
    /// Code de remise d'une copie d'examen : huit caractères tirés de son sceau, que l'apprenant recopie sur la feuille
    /// d'émargement à la fin de la séance. Studio affiche le code de chaque copie : une copie retouchée après la séance
    /// (déposée le soir sur l'ENT) ou échangée avec celle d'un camarade n'a plus le code noté sur la feuille.
    /// </summary>
    public static class HandInCode
    {
        // Base 32 sans les caractères qui se confondent à la main : ni I ni 1, ni O ni 0
        private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        /// <summary>« ABCD-EFGH », d'après les 40 premiers bits du sceau ; null sans sceau lisible.</summary>
        public static string? From(string? seal)
        {
            if (seal is null || seal.Length < 10) return null;
            byte[] bytes;
            try { bytes = Convert.FromHexString(seal.AsSpan(0, 10)); }
            catch (FormatException) { return null; }
            var bits = 0UL;
            foreach (var b in bytes) bits = (bits << 8) | b;
            var code = new char[8];
            for (var i = 7; i >= 0; i--, bits >>= 5) code[i] = Alphabet[(int)(bits & 31)];
            return $"{new string(code, 0, 4)}-{new string(code, 4, 4)}";
        }
    }
}
