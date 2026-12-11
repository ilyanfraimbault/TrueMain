//! Writing the app's JSON files whole or not at all.

use std::fs;
use std::io;
use std::path::Path;

use serde::Serialize;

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
