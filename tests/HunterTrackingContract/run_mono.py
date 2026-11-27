"""Run the isolated tracking checks in original game Mono, without starting Unity."""
import ctypes
import os
from pathlib import Path
import sys

if len(sys.argv) not in (5, 6):
    raise SystemExit("Usage: run_mono.py <game directory> <Hunter_Legacy.dll> <runner.exe> <accept|reject|full> [merged SecondaryAttacks.dll]")
game, hunter, runner = (Path(p).resolve() for p in sys.argv[1:4])
mode = sys.argv[4]
mod = Path(sys.argv[5]).resolve() if len(sys.argv) == 6 else None
managed = game / "valheim_Data" / "Managed"
if not managed.is_dir():
    managed = game / "valheim_server_Data" / "Managed"
core = game / "BepInEx" / "core"
runtime = game / "MonoBleedingEdge"
directory_handle = os.add_dll_directory(str(runtime / "EmbedRuntime"))
mono = ctypes.CDLL(str(runtime / "EmbedRuntime" / "mono-2.0-bdwgc.dll"))
mono.mono_set_dirs.argtypes = [ctypes.c_char_p, ctypes.c_char_p]
mono.mono_set_assemblies_path.argtypes = [ctypes.c_char_p]
mono.mono_jit_init_version.argtypes = [ctypes.c_char_p, ctypes.c_char_p]
mono.mono_jit_init_version.restype = ctypes.c_void_p
mono.mono_domain_assembly_open.argtypes = [ctypes.c_void_p, ctypes.c_char_p]
mono.mono_domain_assembly_open.restype = ctypes.c_void_p
mono.mono_jit_exec.argtypes = [ctypes.c_void_p, ctypes.c_void_p, ctypes.c_int, ctypes.POINTER(ctypes.c_char_p)]
mono.mono_jit_exec.restype = ctypes.c_int
mono.mono_set_dirs(str(managed).encode(), str(runtime / "etc").encode())
search = [managed, core, hunter.parent, runner.parent]
if mod:
    search.append(mod.parent)
mono.mono_set_assemblies_path(os.pathsep.join(map(str, search)).encode())
domain = mono.mono_jit_init_version(b"HunterTrackingRegression", b"v4.0.30319")
if not domain:
    raise SystemExit("Could not initialize game Mono")
assembly = mono.mono_domain_assembly_open(domain, str(runner).encode())
if not assembly:
    raise SystemExit("Could not load check assembly")
args = [str(p).encode() for p in (runner, hunter, managed, core, mode)]
if mod:
    args.append(str(mod).encode())
argv = (ctypes.c_char_p * len(args))(*args)
raise SystemExit(mono.mono_jit_exec(domain, assembly, len(args), argv))
