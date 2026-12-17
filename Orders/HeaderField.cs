using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Ava.WarehouseSource
{
    public sealed class HeaderField
    {
        public readonly string Key;
        public readonly string Label;
        public readonly int MaximumLength;
        public readonly bool Required;
        public readonly string Section;

        public HeaderField(string key, string label, int maximumLength, bool required, string section)
        {
            Key = key;
            Label = label;
            MaximumLength = maximumLength;
            Required = required;
            Section = section;
        }
    }
}
