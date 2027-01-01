//! Unpacks your own decrypted dump of Shin Megami Tensei IV (USA), so that
//! Burroughs.Probe can convert it.
//!
//!     smt4-extract <rom> <out dir>
//!
//! What it writes under <out dir>:
//!
//! - romfs/            every file of the game's RomFS, as it is
//! - exefs/code.bin    the game's program, decompressed: some tables are only there
//!
//! Nothing it writes may be shared: it's all the game's.
//!
//! Derived from the extractor of smt4-recomp (MIT, Copyright (c) 2026 felip),
//! and built on the RomFS reader of Zakuro (MIT, Copyright (c) 2026 fearkov).

use std::fs;
use std::path::{Path, PathBuf};
use std::process::ExitCode;
use std::sync::atomic::{AtomicUsize, Ordering};

use rayon::prelude::*;
use zakuro_fs::romfs::{FileEntry, RomFs};
use zakuro_fs::Title;

const TITLE_ID: u64 = 0x0004_0000_000E_5C00;

struct Asset {
    /// the path in the RomFS, without the leading slash
    path: String,
    entry: FileEntry,
}

fn main() -> ExitCode {
    let args: Vec<String> = std::env::args().skip(1).collect();
    let [rom, out] = args.as_slice() else {
        eprintln!("usage: smt4-extract <rom> <out dir>");
        return ExitCode::FAILURE;
    };
    let title = match Title::load(rom) {
        Ok(title) => title,
        Err(error) => {
            eprintln!("could not read {rom}: {error} (it has to be a decrypted .3ds/.cci/.cxi)");
            return ExitCode::FAILURE;
        }
    };
    if title.program_id() != TITLE_ID {
        eprintln!("{rom} is title {:016X}, this is for Shin Megami Tensei IV (USA), {TITLE_ID:016X}", title.program_id());
        return ExitCode::FAILURE;
    }
    let Some(romfs) = &title.romfs else {
        eprintln!("{rom} has no RomFS this can read");
        return ExitCode::FAILURE;
    };

    let (assets, out) = (list(romfs), PathBuf::from(out));
    let total: u64 = assets.iter().map(|a| a.entry.data_size).sum();
    println!("{} files, {} MiB", assets.len(), total >> 20);

    let (done, failed) = (AtomicUsize::new(0), AtomicUsize::new(0));
    let step = (assets.len() / 10).max(1);
    let report = |path: &str, result: Result<(), String>| {
        if let Err(error) = result {
            failed.fetch_add(1, Ordering::Relaxed);
            eprintln!("  {path}: {error}");
        }
    };
    assets.par_iter().for_each(|asset| {
        let data = title.read_romfs(&asset.entry, 0, asset.entry.data_size as usize);
        report(&asset.path, match data {
            Some(data) => write(&out.join("romfs").join(&asset.path), data),
            None => Err("could not be read".to_owned()),
        });
        let n = done.fetch_add(1, Ordering::Relaxed) + 1;
        if n % step == 0 || n == assets.len() {
            println!("  {n} of {}", assets.len());
        }
    });
    report("code.bin", title.code().map_err(|e| e.to_string()).and_then(|code| write(&out.join("exefs").join("code.bin"), &code)));

    println!("done, in {}", out.display());
    match failed.into_inner() {
        0 => ExitCode::SUCCESS,
        n => {
            eprintln!("{n} files failed, see above");
            ExitCode::FAILURE
        }
    }
}

/// every file in the RomFS, with its path
fn list(romfs: &RomFs) -> Vec<Asset> {
    let mut out = Vec::new();
    let Ok(root) = romfs.root() else { return out };
    let mut stack = vec![(root, String::new())];
    while let Some((dir, prefix)) = stack.pop() {
        for (_, file) in romfs.files(&dir) {
            out.push(Asset { path: format!("{prefix}{}", file.name), entry: file });
        }
        for (_, sub) in romfs.subdirs(&dir) {
            let path = if sub.name.is_empty() { prefix.clone() } else { format!("{prefix}{}/", sub.name) };
            stack.push((sub, path));
        }
    }
    out.sort_by(|a, b| a.path.cmp(&b.path));
    out
}

fn write(path: &Path, data: &[u8]) -> Result<(), String> {
    if let Some(dir) = path.parent() {
        fs::create_dir_all(dir).map_err(|e| format!("{}: {e}", dir.display()))?;
    }
    fs::write(path, data).map_err(|e| format!("{}: {e}", path.display()))
}
