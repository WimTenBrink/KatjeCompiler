# CSV Core

The optional `csv` runtime core provides a bounded in-place RFC-4180 CSV/TSV record parser and escaped field, delimiter, and newline output helpers. Parsing returns the field count or `-1` for malformed input or insufficient field capacity. Parsed strings point into the caller's mutable line buffer; each input line must be complete and NUL-terminated. Set the delimiter to `,` for CSV or `\t` for TSV.
