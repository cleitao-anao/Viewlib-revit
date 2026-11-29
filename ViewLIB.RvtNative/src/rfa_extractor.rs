//! Standalone Autodesk Revit Family (`.rfa` / `.rft`) 3D B-Rep & Mesh extractor to glTF 2.0 (`.glb`).
//!
//! Unlike `.rvt` projects, standalone `.rfa` files have no project levels or placed project instances;
//! their 3D forms (`Extrusion`, `Blend`, `Revolve`, `Sweep`, `SweptBlend`, `FreeFormElement`, `GMesh`,
//! and nested `GInstance` sub-families) live directly as `GElement` trees inside `Partitions/*`.

use std::collections::{BTreeMap, BTreeSet};
use std::fmt;
use std::path::Path;

use bimcraft_rvt::{Limits, Revit};
use serde_json::json;

use crate::rvt_brep::graphics::{self, Layouts, Value};
use crate::rvt_brep::shapes::{self, MAX_TRIANGLES, Shape};

#[derive(Debug)]
pub enum RfaError {
    No3DGeometry(String),
    Format(String),
    Io(String),
}

impl fmt::Display for RfaError {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            RfaError::No3DGeometry(m) | RfaError::Format(m) | RfaError::Io(m) => write!(f, "{m}"),
        }
    }
}

/// RGBA linear color `[r, g, b, a]` quantized to 0..=255 for grouping primitives.
type RgbaKey = [u8; 4];

const DEFAULT_COLOR: RgbaKey = [191, 196, 204, 255];
const MAX_NEST_DEPTH: usize = 16;

/// Extracts all 3D B-Rep solids and meshes from a standalone `.rfa` file and writes a `.glb` file.
pub fn convert_rfa_to_glb(input_path: &Path, output_glb_path: &Path) -> Result<usize, RfaError> {
    let mut revit = Revit::open(input_path, Limits::default())
        .map_err(|e| RfaError::Format(format!("Falha ao abrir container OLE do .rfa: {e}")))?;

    let schema = revit
        .schema()
        .map_err(|e| RfaError::Format(format!("Falha ao ler schema Formats/Latest do .rfa: {e}")))?;

    let layouts = Layouts::of(&schema)
        .ok_or_else(|| RfaError::Format("Schema do arquivo .rfa não contém a classe GElement.".to_string()))?;

    let mut partition_names: Vec<String> = revit
        .stream_names()
        .into_iter()
        .filter(|n| n.starts_with("Partitions/"))
        .map(String::from)
        .collect();

    // Sort partitions numerically so newer revisions overwrite older ones
    partition_names.sort_by_key(|name| {
        name.strip_prefix("Partitions/")
            .and_then(|s| s.parse::<u64>().ok())
            .unwrap_or(u64::MAX)
    });

    if partition_names.is_empty() {
        return Err(RfaError::No3DGeometry(
            "Arquivo .rfa não possui partições geométricas (Partitions/*).".to_string(),
        ));
    }

    let mut shapes_by_id: BTreeMap<u32, Shape> = BTreeMap::new();
    let mut colors_by_id: BTreeMap<u32, RgbaKey> = BTreeMap::new();
    let mut synthetic_id: u32 = 0x8000_0000;

    let gelem_tag = layouts.element.to_le_bytes();

    for part_name in &partition_names {
        let Ok(inflated) = revit.inflate_all(part_name) else {
            continue;
        };
        let bytes = &inflated.bytes;

        extract_material_colors(bytes, &schema, &layouts, &mut colors_by_id);

        for p in memchr::memmem::find_iter(bytes, &gelem_tag) {
            if let Ok(tree) = graphics::read(bytes, p + 2, &layouts) {
                if is_hidden_or_void_gelement(&tree, &layouts) {
                    continue;
                }
                if let Some(shape) = shapes::extract_loose(&tree, &layouts) {
                    if is_flat_2d_annotation(&shape) {
                        continue;
                    }
                    let elem_id = extract_root_element_id(&tree, &layouts).unwrap_or_else(|| {
                        let next = synthetic_id;
                        synthetic_id = synthetic_id.wrapping_add(1);
                        next
                    });
                    shapes_by_id.insert(elem_id, shape);
                }
            }
        }
    }

    if shapes_by_id.is_empty() {
        return Err(RfaError::No3DGeometry(
            "Nenhum sólido 3D ou malha encontrado neste arquivo .rfa (pode ser uma família 2D/anotação).".to_string(),
        ));
    }

    // Any ID targeted by a `GInstance` is a nested symbol definition; don't emit it unplaced at the origin
    let referenced_symbols: BTreeSet<u32> = shapes_by_id
        .values()
        .flat_map(|s| s.placed.iter().map(|(sym_id, _)| *sym_id))
        .collect();

    let root_ids: Vec<u32> = shapes_by_id
        .keys()
        .copied()
        .filter(|id| !referenced_symbols.contains(id))
        .collect();

    let mut all_tris: Vec<[[f64; 3]; 3]> = Vec::new();
    let mut all_mats: Vec<Option<u32>> = Vec::new();
    let mut dummy_marks: Vec<[f64; 3]> = Vec::new();

    let ids_to_emit = if root_ids.is_empty() {
        shapes_by_id.keys().copied().collect::<Vec<_>>()
    } else {
        root_ids
    };

    for id in ids_to_emit {
        let mut stack = vec![id];
        collect_expanded(
            id,
            &shapes_by_id,
            &mut stack,
            &mut all_tris,
            &mut dummy_marks,
            &mut all_mats,
        );
    }

    if all_tris.is_empty() {
        return Err(RfaError::No3DGeometry(
            "A família .rfa não gerou triângulos 3D válidos para visualização.".to_string(),
        ));
    }

    let glb_bytes = build_glb(&all_tris, &all_mats, &colors_by_id)?;

    if let Some(parent) = output_glb_path.parent() {
        let _ = std::fs::create_dir_all(parent);
    }
    std::fs::write(output_glb_path, &glb_bytes)
        .map_err(|e| RfaError::Io(format!("Falha ao salvar .glb: {e}")))?;

    Ok(all_tris.len())
}

/// Returns true when the root `GElement` represents a Void form (boolean cutter) or hidden/non-rendering geometry.
/// In Revit partitions, Void forms and hidden elements carry flag bit `0x40` (64) on `GElement.m_flags`
/// and/or an inverted empty `m_tightbBox` (`min > max`, ~1e30..-1e30).
fn is_hidden_or_void_gelement(tree: &graphics::Tree, layouts: &Layouts) -> bool {
    let Some(root) = tree.objects.values().next() else {
        return true;
    };

    if let Some(Value::Int(flags)) = layouts.get(root, "m_flags") {
        // Bit 0x40 (64): Void / non-rendering cutting geometry
        if (flags & 0x40) != 0 {
            return true;
        }
    }

    // Check if `m_tightbBox` is inverted (empty box sentinel ~1e30..-1e30)
    if let Some(Value::Object(_, box_vals)) = layouts.get(root, "m_tightbBox")
        && box_vals.len() >= 2
        && let (Some(min_p), Some(max_p)) = (box_vals[0].point(), box_vals[1].point())
    {
        if min_p[0] > max_p[0] || min_p[1] > max_p[1] || min_p[2] > max_p[2] {
            return true;
        }
    }

    false
}

/// Filters out flat 2D regions (masking regions, filled regions, reference planes, 2D control symbols)
/// whose solid bounding box has zero thickness along an axis and no nested 3D instances.
fn is_flat_2d_annotation(shape: &Shape) -> bool {
    if !shape.placed.is_empty() {
        return false;
    }
    let dx = (shape.tight[3] - shape.tight[0]).abs();
    let dy = (shape.tight[4] - shape.tight[1]).abs();
    let dz = (shape.tight[5] - shape.tight[2]).abs();
    // If inverted or completely flat along any axis (< 0.3 mm ≈ 1e-3 ft), it's a 2D planar annotation/masking region
    if shape.tight[0] > shape.tight[3] || shape.tight[1] > shape.tight[4] || shape.tight[2] > shape.tight[5] {
        return true;
    }
    const FLAT_EPS_FT: f64 = 1e-3;
    (dx < FLAT_EPS_FT || dy < FLAT_EPS_FT || dz < FLAT_EPS_FT) && shape.triangles.len() <= 64
}

/// Extracts `m_tag` (the Revit ElementId) from the root `GElement`'s `GInfo` field when available.
fn extract_root_element_id(tree: &graphics::Tree, layouts: &Layouts) -> Option<u32> {
    let root = tree.objects.values().next()?;
    if let Some(Value::Object(info_tag, info_vals)) = layouts.get(root, "m_gInfo").or_else(|| root.values.first())
        && let Some(tag_val) = layouts.field(*info_tag, info_vals, "m_tag")
        && let Some(id) = graphics::element_id(tag_val)
        && let Ok(id32) = u32::try_from(id)
        && id32 > 0
        && id32 < u32::MAX
    {
        return Some(id32);
    }
    None
}

fn collect_expanded(
    id: u32,
    shapes_by_id: &BTreeMap<u32, Shape>,
    stack: &mut Vec<u32>,
    out_tris: &mut Vec<[[f64; 3]; 3]>,
    out_marks: &mut Vec<[f64; 3]>,
    out_mats: &mut Vec<Option<u32>>,
) {
    let Some(shape) = shapes_by_id.get(&id) else {
        return;
    };

    if out_tris.len() + shape.triangles.len() <= MAX_TRIANGLES {
        let start_len = out_tris.len();
        out_tris.extend_from_slice(&shape.triangles);
        out_mats.resize(start_len, None);
        out_mats.extend(shape.materials.iter().copied().take(shape.triangles.len()));
        out_mats.resize(out_tris.len(), None);
    }

    if stack.len() >= MAX_NEST_DEPTH {
        return;
    }

    for (sym_id, trf) in &shape.placed {
        if stack.contains(sym_id) {
            continue;
        }
        stack.push(*sym_id);

        let mut child_tris = Vec::new();
        let mut child_marks = Vec::new();
        let mut child_mats = Vec::new();
        collect_expanded(
            *sym_id,
            shapes_by_id,
            stack,
            &mut child_tris,
            &mut child_marks,
            &mut child_mats,
        );

        if !child_tris.is_empty() {
            let child_shape = Shape {
                triangles: child_tris,
                materials: child_mats,
                ..Shape::default()
            };
            let _ = shapes::place(&child_shape, trf, out_tris, out_marks, out_mats);
        }

        stack.pop();
    }
}

/// Scans partition bytes for `GStyle` / `Material` color definitions (`m_color` + `m_transparency`) when present.
fn extract_material_colors(
    bytes: &[u8],
    schema: &bimcraft_rvt::schema::Schema,
    layouts: &Layouts,
    colors: &mut BTreeMap<u32, RgbaKey>,
) {
    for class_name in ["Material", "GStyleElem", "GraphicsStyle"] {
        let Some(tag) = schema.tag(class_name) else {
            continue;
        };
        let tag_bytes = tag.to_le_bytes();
        let u32_at = |at: usize| bytes.get(at..at.checked_add(4)?).and_then(|b| b.try_into().ok()).map(u32::from_le_bytes);
        let u64_at = |at: usize| bytes.get(at..at.checked_add(8)?).and_then(|b| b.try_into().ok()).map(u64::from_le_bytes);

        for p in memchr::memmem::find_iter(bytes, &tag_bytes) {
            let (Some(before), Some(id)) = (p.checked_sub(16).and_then(u64_at), u32_at(p + 10)) else {
                continue;
            };
            if id == 0 || id == u32::MAX || before != u64::from(id) {
                continue;
            }
            if let Ok(fields) = graphics::fields_at(bytes, p + 2, layouts, tag, "m_color")
                && let Some(Value::Int(c)) = layouts.field(tag, &fields, "m_color")
                && *c < (1 << 24)
                && let Ok(rgb) = u32::try_from(*c)
            {
                let le = rgb.to_le_bytes();
                let alpha = layouts
                    .field(tag, &fields, "m_transparency")
                    .and_then(Value::real)
                    .filter(|t| (0.0..=1.0).contains(t))
                    .map(|t| ((1.0 - t) * 255.0).round() as u8)
                    .unwrap_or(255);
                colors.insert(id, [le[0], le[1], le[2], alpha]);
            }
        }
    }
}

/// Builds a binary glTF 2.0 (`.glb`) buffer from triangles in Revit millimetres (Z-up) -> glTF metres (Y-up).
fn build_glb(
    tris: &[[[f64; 3]; 3]],
    mats: &[Option<u32>],
    colors_by_id: &BTreeMap<u32, RgbaKey>,
) -> Result<Vec<u8>, RfaError> {
    // Group non-degenerate triangles by RGBA color
    let mut groups: BTreeMap<RgbaKey, (Vec<[f32; 3]>, Vec<[f32; 3]>, Vec<u32>)> = BTreeMap::new();

    for (idx, tri) in tris.iter().enumerate() {
        // Convert (x, y, z) mm Z-up -> (x/1000, z/1000, -y/1000) m Y-up
        let conv = |p: [f64; 3]| -> [f32; 3] {
            [
                (p[0] * 0.001) as f32,
                (p[2] * 0.001) as f32,
                (-p[1] * 0.001) as f32,
            ]
        };

        let a = conv(tri[0]);
        let b = conv(tri[1]);
        let c = conv(tri[2]);

        let ab = [b[0] - a[0], b[1] - a[1], b[2] - a[2]];
        let ac = [c[0] - a[0], c[1] - a[1], c[2] - a[2]];
        let nx = ab[1] * ac[2] - ab[2] * ac[1];
        let ny = ab[2] * ac[0] - ab[0] * ac[2];
        let nz = ab[0] * ac[1] - ab[1] * ac[0];
        let len_sq = nx * nx + ny * ny + nz * nz;
        if !len_sq.is_finite() || len_sq < 1e-16 {
            continue;
        }
        let inv_len = 1.0 / len_sq.sqrt();
        let n = [nx * inv_len, ny * inv_len, nz * inv_len];

        let rgba = mats
            .get(idx)
            .and_then(|m| *m)
            .and_then(|id| colors_by_id.get(&id).copied())
            .unwrap_or(DEFAULT_COLOR);

        let entry = groups.entry(rgba).or_default();
        let base = entry.0.len() as u32;
        entry.0.extend_from_slice(&[a, b, c]);
        entry.1.extend_from_slice(&[n, n, n]);
        entry.2.extend_from_slice(&[base, base + 1, base + 2]);
    }

    if groups.is_empty() {
        return Err(RfaError::No3DGeometry(
            "Todos os triângulos extraídos eram degenerados.".to_string(),
        ));
    }

    let mut bin_buf: Vec<u8> = Vec::new();
    let mut buffer_views = Vec::new();
    let mut accessors = Vec::new();
    let mut materials_json = Vec::new();
    let mut primitives_json = Vec::new();

    let srgb_to_linear = |c: u8| -> f32 {
        let s = c as f32 / 255.0;
        if s <= 0.04045 {
            s / 12.92
        } else {
            ((s + 0.055) / 1.055).powf(2.4)
        }
    };

    for (rgba, (positions, normals, indices)) in groups {
        let mat_idx = materials_json.len();
        let alpha = rgba[3] as f32 / 255.0;
        materials_json.push(json!({
            "doubleSided": true,
            "alphaMode": if rgba[3] < 255 { "BLEND" } else { "OPAQUE" },
            "pbrMetallicRoughness": {
                "baseColorFactor": [
                    srgb_to_linear(rgba[0]),
                    srgb_to_linear(rgba[1]),
                    srgb_to_linear(rgba[2]),
                    alpha
                ],
                "metallicFactor": 0.1,
                "roughnessFactor": 0.7
            }
        }));

        // Positions bufferView & accessor
        let mut min_p = [f32::INFINITY; 3];
        let mut max_p = [f32::NEG_INFINITY; 3];
        let pos_offset = bin_buf.len();
        for p in &positions {
            for k in 0..3 {
                min_p[k] = min_p[k].min(p[k]);
                max_p[k] = max_p[k].max(p[k]);
                bin_buf.extend_from_slice(&p[k].to_le_bytes());
            }
        }
        let pos_len = bin_buf.len() - pos_offset;
        let pos_bv = buffer_views.len();
        buffer_views.push(json!({
            "buffer": 0,
            "byteOffset": pos_offset,
            "byteLength": pos_len,
            "target": 34962
        }));
        let pos_acc = accessors.len();
        accessors.push(json!({
            "bufferView": pos_bv,
            "componentType": 5126,
            "count": positions.len(),
            "type": "VEC3",
            "min": min_p,
            "max": max_p
        }));

        // Normals bufferView & accessor
        let norm_offset = bin_buf.len();
        for n in &normals {
            for k in 0..3 {
                bin_buf.extend_from_slice(&n[k].to_le_bytes());
            }
        }
        let norm_len = bin_buf.len() - norm_offset;
        let norm_bv = buffer_views.len();
        buffer_views.push(json!({
            "buffer": 0,
            "byteOffset": norm_offset,
            "byteLength": norm_len,
            "target": 34962
        }));
        let norm_acc = accessors.len();
        accessors.push(json!({
            "bufferView": norm_bv,
            "componentType": 5126,
            "count": normals.len(),
            "type": "VEC3"
        }));

        // Indices bufferView & accessor
        let idx_offset = bin_buf.len();
        for idx in &indices {
            bin_buf.extend_from_slice(&idx.to_le_bytes());
        }
        let idx_len = bin_buf.len() - idx_offset;
        let idx_bv = buffer_views.len();
        buffer_views.push(json!({
            "buffer": 0,
            "byteOffset": idx_offset,
            "byteLength": idx_len,
            "target": 34963
        }));
        let idx_acc = accessors.len();
        accessors.push(json!({
            "bufferView": idx_bv,
            "componentType": 5125,
            "count": indices.len(),
            "type": "SCALAR"
        }));

        primitives_json.push(json!({
            "attributes": {
                "POSITION": pos_acc,
                "NORMAL": norm_acc
            },
            "indices": idx_acc,
            "material": mat_idx,
            "mode": 4
        }));
    }

    while !bin_buf.len().is_multiple_of(4) {
        bin_buf.push(0);
    }

    let gltf_json = json!({
        "asset": {
            "version": "2.0",
            "generator": "ViewLIB viewlib_rvt B-Rep Extractor"
        },
        "scene": 0,
        "scenes": [{ "nodes": [0] }],
        "nodes": [{ "mesh": 0, "name": "RevitFamily" }],
        "meshes": [{ "name": "FamilyMesh", "primitives": primitives_json }],
        "materials": materials_json,
        "buffers": [{ "byteLength": bin_buf.len() }],
        "bufferViews": buffer_views,
        "accessors": accessors
    });

    let mut json_bytes = serde_json::to_vec(&gltf_json)
        .map_err(|e| RfaError::Format(format!("Erro ao serializar JSON glTF: {e}")))?;
    while !json_bytes.len().is_multiple_of(4) {
        json_bytes.push(b' ');
    }

    let total_len = 12 + 8 + json_bytes.len() + 8 + bin_buf.len();
    let mut glb = Vec::with_capacity(total_len);

    // GLB Header: magic "glTF" (0x46546C67), version 2, total byte length
    glb.extend_from_slice(&0x46546C67u32.to_le_bytes());
    glb.extend_from_slice(&2u32.to_le_bytes());
    glb.extend_from_slice(&(total_len as u32).to_le_bytes());

    // Chunk 0: JSON (0x4E4F534A)
    glb.extend_from_slice(&(json_bytes.len() as u32).to_le_bytes());
    glb.extend_from_slice(&0x4E4F534Au32.to_le_bytes());
    glb.extend_from_slice(&json_bytes);

    // Chunk 1: BIN (0x004E4942)
    glb.extend_from_slice(&(bin_buf.len() as u32).to_le_bytes());
    glb.extend_from_slice(&0x004E4942u32.to_le_bytes());
    glb.extend_from_slice(&bin_buf);

    Ok(glb)
}
