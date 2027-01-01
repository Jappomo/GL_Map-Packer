#!/usr/bin/env node
// Minimal, dependency-free MCP (Model Context Protocol) server for GL Map Packer.
// It exposes the app's CLI commands as tools so an AI agent (Claude Code, Claude Desktop, Cursor, ...)
// can call them directly. Set GLMAP_EXE to the GLMapPacker.exe path, or pass it as the first argument.
// Transport: newline-delimited JSON-RPC 2.0 over stdio.

'use strict';
const { spawn } = require('child_process');
const path = require('path');

const EXE = process.env.GLMAP_EXE || process.argv[2] ||
  path.join(__dirname, '..', 'GLMapPacker.exe');

// Each tool maps 1:1 to a CLI command. `props` are JSON-schema properties; `required` lists required keys.
// Booleans become bare flags (--flag) when true; everything else becomes --key value.
const S = (type, description, extra) => Object.assign({ type, description }, extra || {});
const TOOLS = [
  { name: 'convert', command: 'convert',
    description: 'Convert a texture map: normals, height, ambient occlusion or luminance.',
    required: ['mode', 'in', 'out'],
    props: {
      mode: S('string', 'normal-to-height | height-to-normal | height-to-ao | color-to-luminance | color-to-normal | normal-to-ao'),
      in: S('string', 'Input image path'), out: S('string', 'Output PNG path'),
      resolution: S('integer', 'Output longest side in px (0 = source size)'),
      strength: S('number', "The mode's main strength"),
      detail: S('string', 'color-to-normal relief: fine | balanced | broad'),
      format: S('string', 'Normal convention: opengl | directx'),
      invert: S('boolean', 'Invert the input height'),
      bits: S('integer', 'PNG bit depth: 8 or 16') } },
  { name: 'merge', command: 'merge',
    description: "Combine a model's materials into one texture set using the UVs as masks. OBJ and glTF/GLB.",
    required: ['model', 'out'],
    props: {
      model: S('string', 'OBJ or glTF/GLB path'), out: S('string', 'Output directory'),
      resolution: S('string', 'auto or a number in px'),
      padding: S('string', 'normal | infinite'),
      bleed: S('integer', 'Edge bleed px (normal padding)'),
      materials: S('string', 'Comma-separated material names or indices (default all)'),
      name: S('string', "Merged material's name (default the first one's)"),
      'no-textures': S('boolean', 'Skip writing the textures'),
      'no-model': S('boolean', 'Skip writing the merged model'),
      bits: S('integer', 'PNG bit depth: 8 or 16') } },
  { name: 'transfer', command: 'transfer',
    description: 'Copy textures from one mesh to another with different UVs or topology. Both must sit in the same place and pose; the destination needs UVs. OBJ and glTF/GLB.',
    required: ['source', 'dest', 'out'],
    props: {
      source: S('string', 'Model with the textures (a GLB brings its own)'),
      dest: S('string', 'Model that receives them'), out: S('string', 'Output directory'),
      albedo: S('string', 'Source texture, when the model does not bring it'), normal: S('string', ''),
      roughness: S('string', ''), metallic: S('string', ''), ao: S('string', ''), height: S('string', ''),
      custom: S('string', 'The studio\'s own map types: "Wetness=wet.png;Layers=layers.png"'),
      material: S('string', 'Source material those textures belong to (default all)'),
      resolution: S('string', 'auto or a number in px'),
      distance: S('number', "Search distance, percent of the source's size (default 5)"),
      fit: S('boolean', 'Scale and centre the destination on the source'),
      format: S('string', 'Normal map convention: opengl | directx'),
      'no-textures': S('boolean', 'Skip writing the textures'),
      'no-model': S('boolean', 'Skip writing the model'),
      bits: S('integer', 'PNG bit depth: 8 or 16') } },
  { name: 'optimize', command: 'optimize',
    description: 'Shrink the textures inside a GLB or glTF and write a new GLB. Geometry, rigs, animations and names are untouched; the source is never overwritten.',
    required: ['in'],
    props: {
      in: S('string', 'GLB or glTF path'), out: S('string', 'Output .glb (default: <name>_Optimized.glb next to it)'),
      'max-size': S('integer', 'Longest side in px, 0 keeps it (default 2048)'),
      format: S('string', 'jpeg (default; textures with transparency stay PNG) | keep'),
      quality: S('integer', 'JPEG quality of color maps, 1 to 100 (default 85)'),
      'data-quality': S('integer', 'JPEG quality of normal maps and masks (default 88)') } },
  { name: 'batch', command: 'batch',
    description: 'Run a saved Batch stack (pack, convert, resize, rename...) over a folder. Use dry-run first to see what it writes.',
    required: ['stack', 'dir'],
    props: {
      stack: S('string', 'A .glbatch file, or the name of a stack in the studio file'), dir: S('string', 'Folder of textures'),
      out: S('string', 'Output folder (default: what the stack says)'), recurse: S('boolean', 'Include subfolders'),
      'dry-run': S('boolean', 'List the outputs without writing'),
      'allow-source-changes': S('boolean', 'Let the stack move or delete its source files. Only when the user asked for it') } },
  { name: 'inject', command: 'inject',
    description: "Write a material preset for Maya, Blender or a studio's own target.",
    required: ['target'],
    props: {
      target: S('string', 'Maya, Blender, or a target from the studio file'),
      albedo: S('string', ''), roughness: S('string', ''), metallic: S('string', ''), normal: S('string', ''),
      ao: S('string', ''), opacity: S('string', ''), emission: S('string', ''), orm: S('string', 'Packed ORM texture'),
      custom: S('string', 'The studio\'s own map types: "Wetness=wet.png"'),
      shader: S('string', 'One of the target\'s shaders (default the first)'), material: S('string', 'Material name (default from the file names)'),
      'pack-orm': S('boolean', 'Pack AO, roughness and metallic into one ORM texture') } },
  { name: 'studio', command: 'studio',
    description: 'Report the studio file in use: its presets, stacks, Injector targets and any mistakes.',
    required: [], props: {} },
  { name: 'validate', command: 'validate',
    description: 'Check a PBR texture set against albedo, metal and roughness rules; optionally write fixed maps.',
    required: [],
    props: {
      albedo: S('string', 'Albedo/base color path'), normal: S('string', 'Normal path'),
      roughness: S('string', 'Roughness path'), metallic: S('string', 'Metallic path'), ao: S('string', 'AO path'),
      fix: S('boolean', 'Write auto-corrected maps'), 'out-dir': S('string', 'Where to write fixed maps'),
      bits: S('integer', 'PNG bit depth: 8 or 16') } },
  { name: 'pack', command: 'pack',
    description: 'Pack grayscale maps into the channels of one texture (e.g. AO/Rough/Metal into ORM).',
    required: ['out'],
    props: {
      r: S('string', 'File for the red channel, e.g. ao.png or ao.png:R'),
      g: S('string', 'File for the green channel'), b: S('string', 'File for the blue channel'),
      a: S('string', 'File for the alpha channel'), out: S('string', 'Output path') } },
  { name: 'unpack', command: 'unpack',
    description: 'Split a texture into its R, G, B and A channels.',
    required: ['in'], props: { in: S('string', 'Input image'), 'out-dir': S('string', 'Output directory') } },
  { name: 'resize', command: 'resize',
    description: 'Resize an image to an exact size.',
    required: ['in', 'out', 'width', 'height'],
    props: { in: S('string', ''), out: S('string', ''), width: S('integer', ''), height: S('integer', ''),
      filter: S('string', 'smooth | sharp | nearest') } },
  { name: 'upscale', command: 'upscale',
    description: 'Upscale an image x2 or x4 with a filter.',
    required: ['in', 'out'],
    props: { in: S('string', ''), out: S('string', ''), factor: S('integer', '2 or 4'), filter: S('string', 'sharp | smooth') } },
  { name: 'adjust', command: 'adjust',
    description: 'Flip the green channel (OpenGL/DirectX), flip, or invert an image.',
    required: ['in', 'out', 'op'],
    props: { in: S('string', ''), out: S('string', ''), op: S('string', 'flip-green | flip-v | flip-h | invert') } },
  { name: 'atlas', command: 'atlas',
    description: 'Pack a folder of texture sets into one atlas per map type.',
    required: ['dir', 'out'],
    props: { dir: S('string', 'Folder of texture sets'), out: S('string', 'Output directory'),
      size: S('integer', 'Atlas size px'), 'material-size': S('integer', 'Tile size per material px (default 1024)'), padding: S('integer', 'Padding px'), name: S('string', 'Base name'),
      bits: S('integer', 'PNG bit depth: 8 or 16') } },
];

function runCli(command, params) {
  return new Promise((resolve) => {
    const args = [command];
    for (const [k, v] of Object.entries(params || {})) {
      if (v === false || v === null || v === undefined) continue;
      if (v === true) { args.push('--' + k); } else { args.push('--' + k, String(v)); }
    }
    const child = spawn(EXE, args, { windowsHide: true });
    let out = '', err = '';
    child.stdout.on('data', d => out += d);
    child.stderr.on('data', d => err += d);
    child.on('error', e => resolve({ ok: false, error: 'Could not run GLMapPacker.exe: ' + e.message }));
    child.on('close', code => {
      const text = (out.trim() || err.trim());
      try { resolve(JSON.parse(text)); }
      catch { resolve({ ok: code === 0, exit: code, output: text }); }
    });
  });
}

function send(msg) { process.stdout.write(JSON.stringify(msg) + '\n'); }

async function handle(msg) {
  const { id, method, params = {} } = msg;
  if (method === 'initialize') {
    send({ jsonrpc: '2.0', id, result: {
      protocolVersion: '2024-11-05',
      capabilities: { tools: {} },
      serverInfo: { name: 'gl-map-packer', version: '2.0.5' } } });
  } else if (method === 'ping') {
    send({ jsonrpc: '2.0', id, result: {} });
  } else if (method === 'tools/list') {
    send({ jsonrpc: '2.0', id, result: { tools: TOOLS.map(t => ({
      name: t.name, description: t.description,
      inputSchema: { type: 'object', properties: t.props, required: t.required } })) } });
  } else if (method === 'tools/call') {
    const tool = TOOLS.find(t => t.name === params.name);
    if (!tool) { send({ jsonrpc: '2.0', id, error: { code: -32602, message: 'Unknown tool: ' + params.name } }); return; }
    const result = await runCli(tool.command, params.arguments || {});
    send({ jsonrpc: '2.0', id, result: {
      content: [{ type: 'text', text: JSON.stringify(result) }],
      isError: result.ok === false } });
  } else if (id !== undefined) {
    send({ jsonrpc: '2.0', id, error: { code: -32601, message: 'Method not found: ' + method } });
  }
  // notifications (no id), e.g. notifications/initialized: ignore.
}

let buf = '';
process.stdin.setEncoding('utf8');
process.stdin.on('data', chunk => {
  buf += chunk;
  let nl;
  while ((nl = buf.indexOf('\n')) >= 0) {
    const line = buf.slice(0, nl).trim();
    buf = buf.slice(nl + 1);
    if (line) { try { handle(JSON.parse(line)); } catch {} }
  }
});
process.stdin.on('end', () => { /* exit naturally once pending work drains */ });
