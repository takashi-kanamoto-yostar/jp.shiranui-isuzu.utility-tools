using System.Globalization;

namespace IsuzuUtilityTools.ModalTransform
{
    /// <summary>
    /// Collects the digits typed during a modal session, mirroring Blender's numeric entry:
    /// digits and a single decimal point accumulate, and the minus key toggles the sign
    /// wherever the caret happens to be.
    /// </summary>
    internal sealed class NumericInputBuffer
    {
        private string text = string.Empty;

        /// <summary>True once anything has been typed, including a lone minus sign.</summary>
        public bool HasInput => this.text.Length > 0;

        /// <summary>The raw text typed so far, without a caret.</summary>
        public string Text => this.text;

        /// <summary>
        /// Feeds one character to the buffer. Returns false when the character is not part of
        /// a number, so the caller can fall through to its other key handling.
        /// </summary>
        public bool Append(char c)
        {
            if (c >= '0' && c <= '9')
            {
                this.text += c;
                return true;
            }

            if (c == '.' || c == ',')
            {
                // テンキーの小数点がロケールによってカンマで来ることがあるので、どちらも受ける。
                if (this.text.Contains('.'))
                {
                    return true;
                }

                this.text += '.';
                return true;
            }

            if (c == '-')
            {
                this.text = this.text.StartsWith("-") ? this.text.Substring(1) : $"-{this.text}";
                return true;
            }

            return false;
        }

        /// <summary>Removes the last character. Returns false when there was nothing to remove.</summary>
        public bool Backspace()
        {
            if (this.text.Length == 0)
            {
                return false;
            }

            this.text = this.text.Substring(0, this.text.Length - 1);
            return true;
        }

        /// <summary>Discards everything typed so far.</summary>
        public void Clear()
        {
            this.text = string.Empty;
        }

        /// <summary>
        /// Parses the buffer. Returns false for input that is not yet a number, such as an
        /// empty buffer, a lone "-", or "-.".
        /// </summary>
        public bool TryGetValue(out float value)
        {
            return float.TryParse(this.text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        /// <summary>Returns the buffer with a trailing caret for display in the HUD.</summary>
        public string ToDisplayString()
        {
            return $"{this.text}|";
        }
    }
}
