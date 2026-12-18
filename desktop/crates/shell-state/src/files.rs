//! The app's JSON files: read field by field, written whole or not at all.

use std::fs;
use std::io;
use std::path::Path;

use serde::de::DeserializeOwned;
use serde::Serialize;
use serde_json::Value;

/// One field of a JSON file, or `None` when absent or invalid — so a bad
/// field falls back to its default alone instead of failing the whole file.
pub fn read_field<T: DeserializeOwned>(value: Option<&Value>) -> Option<T> {
    serde_json::from_value(value?.clone()).ok()
}

/// Write `body` to `path` through a temporary file beside it
/// (`recording.json.tmp`) renamed over it, so a crash mid-write never leaves
/// half a file behind. Creates the parent directory.
pub fn write_atomic(path: &Path, body: &[u8]) -> io::Result<()> {
    if let Some(parent) = path.parent() {
        fs::create_dir_all(parent)?;
    }
    let temporary = path.with_extension("json.tmp");
    fs::write(&temporary, body)?;
    fs::rename(&temporary, path)
}

/// `value` as pretty JSON, written with [`write_atomic`].
pub fn write_json_atomic<T: Serialize + ?Sized>(path: &Path, value: &T) -> io::Result<()> {
    let body = serde_json::to_vec_pretty(value).map_err(io::Error::other)?;
    write_atomic(path, &body)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_field_reads_as_none_when_absent_or_invalid() {
        let fields = serde_json::json!({ "scale": 1.5, "show": "yes" });
        assert_eq!(read_field::<f64>(fields.get("scale")), Some(1.5));
        assert_eq!(read_field::<bool>(fields.get("show")), None);
        assert_eq!(read_field::<bool>(fields.get("missing")), None);
    }

    #[test]
    fn writes_the_whole_file_and_leaves_no_temporary_behind() {
        let root = tempfile::tempdir().unwrap();
        let path = root.path().join("nested").join("settings.json");
        write_json_atomic(&path, &serde_json::json!({ "version": 1 })).unwrap();
        write_json_atomic(&path, &serde_json::json!({ "version": 2 })).unwrap();
        let read: serde_json::Value =
            serde_json::from_str(&fs::read_to_string(&path).unwrap()).unwrap();
        assert_eq!(read["version"], 2);
        assert!(!root
            .path()
            .join("nested")
            .join("settings.json.tmp")
            .exists());
    }

    #[test]
    fn writes_bytes_as_given_creating_the_folder() {
        let root = tempfile::tempdir().unwrap();
        let path = root.path().join("a").join("b").join("win.json");
        write_atomic(&path, b"[0.5,0.6]").unwrap();
        assert_eq!(fs::read(&path).unwrap(), b"[0.5,0.6]");
    }
}
