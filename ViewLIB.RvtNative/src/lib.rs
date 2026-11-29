//! Native C-ABI bridge (`viewlib_rvt.dll`) for ViewLIB (.NET 8 WPF).
//!
//! Powered by `bimcraft-rvt` and `bimcraft-core` (Apache-2.0, IPedrax/BIMCraft).
//! Converts Autodesk Revit `.rvt` and `.rfa` files to glTF 2.0 binary (`.glb`) in-process
//! without launching Autodesk Revit or any external CLI executable.

mod rfa_extractor;
mod rvt_brep;

use std::ffi::{CStr, CString};
use std::os::raw::c_char;
use std::panic::{AssertUnwindSafe, catch_unwind};
use std::path::Path;

/// Return codes for FFI calls.
pub const ERR_OK: i32 = 0;
pub const ERR_CONVERSION_FAILED: i32 = 1;
pub const ERR_UNSUPPORTED_FAMILY: i32 = 2;
pub const ERR_INVALID_ARGS: i32 = 3;
pub const ERR_INTERNAL_PANIC: i32 = 4;

static VERSION_CSTR: &[u8] = b"viewlib_rvt 0.2.0 (bimcraft-rvt B-Rep + RVT)\0";

/// Returns a null-terminated UTF-8 string with the native library version.
#[unsafe(no_mangle)]
pub extern "C" fn viewlib_rvt_version() -> *const c_char {
    VERSION_CSTR.as_ptr() as *const c_char
}

/// Converts a Revit file (`.rvt`) to a binary glTF 2.0 (`.glb`) file on disk.
///
/// # Safety
/// - `input_path_utf8` and `output_glb_path_utf8` must be valid null-terminated UTF-8 strings.
/// - `err_buf` (if non-null) must point to a writable buffer of at least `err_buf_len` bytes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn viewlib_convert_to_glb(
    input_path_utf8: *const c_char,
    output_glb_path_utf8: *const c_char,
    err_buf: *mut c_char,
    err_buf_len: usize,
) -> i32 {
    let result = catch_unwind(AssertUnwindSafe(|| {
        if input_path_utf8.is_null() || output_glb_path_utf8.is_null() {
            write_error(err_buf, err_buf_len, "Caminho de entrada ou saída nulo.");
            return ERR_INVALID_ARGS;
        }

        let input_str = match unsafe { CStr::from_ptr(input_path_utf8) }.to_str() {
            Ok(s) if !s.trim().is_empty() => s,
            _ => {
                write_error(err_buf, err_buf_len, "Caminho de entrada UTF-8 inválido.");
                return ERR_INVALID_ARGS;
            }
        };

        let output_str = match unsafe { CStr::from_ptr(output_glb_path_utf8) }.to_str() {
            Ok(s) if !s.trim().is_empty() => s,
            _ => {
                write_error(err_buf, err_buf_len, "Caminho de saída UTF-8 inválido.");
                return ERR_INVALID_ARGS;
            }
        };

        let input_path = Path::new(input_str);
        if !input_path.exists() {
            write_error(err_buf, err_buf_len, "Arquivo Revit de entrada não encontrado.");
            return ERR_CONVERSION_FAILED;
        }

        let ext = input_path
            .extension()
            .and_then(|e| e.to_str())
            .unwrap_or("")
            .to_ascii_lowercase();

        if ext == "rfa" || ext == "rft" {
            match rfa_extractor::convert_rfa_to_glb(input_path, Path::new(output_str)) {
                Ok(_) => return ERR_OK,
                Err(rfa_extractor::RfaError::No3DGeometry(msg)) => {
                    write_error(err_buf, err_buf_len, &msg);
                    return ERR_UNSUPPORTED_FAMILY;
                }
                Err(e) => {
                    write_error(err_buf, err_buf_len, &e.to_string());
                    return ERR_CONVERSION_FAILED;
                }
            }
        }

        let stem = input_path
            .file_stem()
            .map(|s| s.to_string_lossy().into_owned())
            .unwrap_or_else(|| "Project".to_string());

        let imported = match bimcraft_rvt::import_path(input_path, &stem) {
            Ok(imp) => imp,
            Err(e) => {
                write_error(err_buf, err_buf_len, &format!("Falha ao importar arquivo Revit: {e}"));
                return ERR_CONVERSION_FAILED;
            }
        };

        let exported = match bimcraft_core::gltf::export(&imported.model) {
            Ok(exp) => exp,
            Err(e) => {
                write_error(err_buf, err_buf_len, &format!("Falha ao gerar cena glTF (.glb): {e}"));
                return ERR_CONVERSION_FAILED;
            }
        };

        if let Some(parent) = Path::new(output_str).parent() {
            let _ = std::fs::create_dir_all(parent);
        }

        if let Err(e) = std::fs::write(output_str, &exported.bytes) {
            write_error(err_buf, err_buf_len, &format!("Falha ao gravar arquivo .glb: {e}"));
            return ERR_CONVERSION_FAILED;
        }

        ERR_OK
    }));

    match result {
        Ok(code) => code,
        Err(_) => {
            write_error(err_buf, err_buf_len, "Erro interno (panic) no motor nativo viewlib_rvt.");
            ERR_INTERNAL_PANIC
        }
    }
}

/// Inspects a Revit `.rvt` or `.rfa` file and writes a JSON summary (version, build, categories, levels).
///
/// The returned string in `*out_ptr` must be freed by calling `viewlib_free_string`.
///
/// # Safety
/// - `input_path_utf8` must be a valid null-terminated UTF-8 string.
/// - `out_ptr` must be a valid non-null pointer.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn viewlib_inspect_revit_json(
    input_path_utf8: *const c_char,
    out_ptr: *mut *mut c_char,
    err_buf: *mut c_char,
    err_buf_len: usize,
) -> i32 {
    let result = catch_unwind(AssertUnwindSafe(|| {
        if input_path_utf8.is_null() || out_ptr.is_null() {
            write_error(err_buf, err_buf_len, "Argumentos inválidos para inspeção.");
            return ERR_INVALID_ARGS;
        }

        let input_str = match unsafe { CStr::from_ptr(input_path_utf8) }.to_str() {
            Ok(s) if !s.trim().is_empty() => s,
            _ => {
                write_error(err_buf, err_buf_len, "Caminho UTF-8 inválido.");
                return ERR_INVALID_ARGS;
            }
        };

        let mut revit = match bimcraft_rvt::Revit::open(Path::new(input_str), bimcraft_rvt::Limits::default()) {
            Ok(r) => r,
            Err(e) => {
                write_error(err_buf, err_buf_len, &format!("Falha ao abrir arquivo Revit: {e}"));
                return ERR_CONVERSION_FAILED;
            }
        };

        let basic = match revit.basic_file_info() {
            Ok(b) => b,
            Err(e) => {
                write_error(err_buf, err_buf_len, &format!("Falha ao ler BasicFileInfo: {e}"));
                return ERR_CONVERSION_FAILED;
            }
        };

        let atom = revit.document_atom().ok().flatten();
        let inventory_json = match revit.inventory() {
            Ok(inv) => serde_json::json!({
                "declared": inv.declared,
                "total": inv.elements.len(),
                "placed": inv.elements.iter().filter(|e| e.placed).count(),
                "levels": inv.levels.len()
            }),
            Err(e) => serde_json::json!({ "error": e.to_string() }),
        };

        let payload = serde_json::json!({
            "release": basic.release,
            "build": basic.build,
            "worksharing": basic.worksharing,
            "title": atom.as_ref().and_then(|a| a.title.clone()),
            "inventory": inventory_json
        });

        match CString::new(payload.to_string()) {
            Ok(cstr) => {
                unsafe {
                    *out_ptr = cstr.into_raw();
                }
                ERR_OK
            }
            Err(_) => {
                write_error(err_buf, err_buf_len, "Falha ao serializar JSON.");
                ERR_CONVERSION_FAILED
            }
        }
    }));

    match result {
        Ok(code) => code,
        Err(_) => {
            write_error(err_buf, err_buf_len, "Erro interno (panic) durante inspeção.");
            ERR_INTERNAL_PANIC
        }
    }
}

/// Frees a UTF-8 string allocated by `viewlib_inspect_revit_json`.
///
/// # Safety
/// `ptr` must have been returned by `viewlib_inspect_revit_json` and must not be freed twice.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn viewlib_free_string(ptr: *mut c_char) {
    if !ptr.is_null() {
        let _ = unsafe { CString::from_raw(ptr) };
    }
}

fn write_error(buf: *mut c_char, buf_len: usize, msg: &str) {
    if buf.is_null() || buf_len == 0 {
        return;
    }
    let bytes = msg.as_bytes();
    let copy_len = bytes.len().min(buf_len - 1);
    unsafe {
        std::ptr::copy_nonoverlapping(bytes.as_ptr(), buf as *mut u8, copy_len);
        *buf.add(copy_len) = 0;
    }
}
