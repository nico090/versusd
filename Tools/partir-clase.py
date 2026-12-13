"""Lista y reparte los miembros de una clase C# en archivos partial, sin cambiar una linea.

Uso:
  python Tools/partir-clase.py list      <Clase.cs>
  python Tools/partir-clase.py split     <Clase.cs> <plan.json>
  python Tools/partir-clase.py verificar <Clase.cs>     # contra HEAD: nada falta, nada sobra

El principal conserva su nombre y su .meta (ningun prefab pierde la referencia); los nuevos
son Clase.<Sufijo>.cs con .meta propio. Los miembros con SyncVar/SyncList NO se mueven: con
partial el orden de campos entre archivos lo decide el compilador, y cliente y DS tienen que
serializar igual (check-repo.ps1 lo controla). Despues: check-compile.ps1.

plan.json: {"Sufijo": {"doc": "...", "members": ["Nombre", "Nombre#2", "L123", ...]}, ...}
Un miembro se identifica por nombre (el primero con ese nombre; "Nombre#2" el segundo) o
por "L<linea>" de inicio que da `list`.
"""
import io, json, re, sys, os, uuid


def lex_depths(text):
    """Devuelve, por cada caracter de codigo, la profundidad de llaves; ignora strings y comentarios.
    Produce lista de (indice, char) solo de las llaves reales."""
    i, n = 0, len(text)
    braces = []
    interp_stack = []  # por cada string interpolado abierto: profundidad de llaves dentro
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ''
        if c == '/' and nxt == '/':
            j = text.find('\n', i)
            i = n if j < 0 else j
            continue
        if c == '/' and nxt == '*':
            j = text.find('*/', i + 2)
            i = n if j < 0 else j + 2
            continue
        if c == "'":
            # char literal
            j = i + 1
            while j < n and text[j] != "'":
                if text[j] == '\\':
                    j += 1
                j += 1
            i = j + 1
            continue
        if c in '$@' or c == '"':
            # detectar prefijo de string
            k = i
            verbatim = interp = False
            while k < n and text[k] in '$@':
                if text[k] == '$':
                    interp = True
                else:
                    verbatim = True
                k += 1
            if k < n and text[k] == '"':
                i = skip_string(text, k + 1, verbatim, interp, braces)
                continue
        if c in '{}':
            braces.append((i, c))
        i += 1
    return braces


def skip_string(text, i, verbatim, interp, braces):
    n = len(text)
    while i < n:
        c = text[i]
        if not verbatim and c == '\\':
            i += 2
            continue
        if c == '"':
            if verbatim and i + 1 < n and text[i + 1] == '"':
                i += 2
                continue
            return i + 1
        if interp and c == '{':
            if i + 1 < n and text[i + 1] == '{':
                i += 2
                continue
            # expresion interpolada: saltar hasta la llave que cierra, respetando strings anidados
            depth = 1
            i += 1
            while i < n and depth:
                d = text[i]
                if d == '"':
                    i = skip_string(text, i + 1, False, False, braces)
                    continue
                if d == '{':
                    depth += 1
                elif d == '}':
                    depth -= 1
                i += 1
            continue
        i += 1
    return i


def parse(path):
    raw = io.open(path, encoding='utf-8-sig', newline='').read()
    nl = '\r\n' if '\r\n' in raw else '\n'
    text = raw.replace('\r\n', '\n')
    lines = text.split('\n')
    # offset de inicio de cada linea
    starts = [0]
    for ln in lines[:-1]:
        starts.append(starts[-1] + len(ln) + 1)

    def line_of(off):
        lo, hi = 0, len(starts) - 1
        while lo < hi:
            mid = (lo + hi + 1) // 2
            if starts[mid] <= off:
                lo = mid
            else:
                hi = mid - 1
        return lo

    braces = lex_depths(text)
    # ubicar la clase: la primera llave de nivel 2 cuya linea anterior declara "class"
    # la clase que se llama como el archivo (puede haber structs o clases antes)
    stem = os.path.basename(path).split('.')[0]
    depth = 0
    blocks = []
    cur_open = None
    for off, ch in braces:
        if ch == '{':
            depth += 1
            if depth == 2:
                cur_open = off
        else:
            if depth == 2:
                blocks.append((cur_open, off))
            depth -= 1
    class_open = class_close = None
    for bo, bc in blocks:
        li = line_of(bo)
        k = li
        while k >= 0 and not re.search(r'\b(class|struct|interface|enum)\s', lines[k]):
            k -= 1
        if k >= 0 and re.search(r'\bclass\s+' + re.escape(stem) + r'\b', lines[k]):
            class_open, class_close = bo, bc
            break
    if class_open is None:
        class_open, class_close = blocks[0]
    open_line, close_line = line_of(class_open), line_of(class_close)

    # miembros: rangos de lineas dentro del cuerpo de la clase, cortados donde la profundidad
    # vuelve a 2 al final de una linea (fin de bloque o de ';').
    depth_at_line_end = {}
    depth = 0
    bi = 0
    for ln_idx in range(len(lines)):
        end_off = starts[ln_idx] + len(lines[ln_idx])
        while bi < len(braces) and braces[bi][0] <= end_off:
            depth += 1 if braces[bi][1] == '{' else -1
            bi += 1
        depth_at_line_end[ln_idx] = depth

    members = []
    cur = []
    for ln_idx in range(open_line + 1, close_line):
        ln = lines[ln_idx]
        cur.append(ln_idx)
        stripped = ln.strip()
        d = depth_at_line_end[ln_idx]
        is_code = stripped and not stripped.startswith('//') and not stripped.startswith('[') \
            and not stripped.startswith('#')
        if d == 2 and is_code and (stripped.endswith('}') or stripped.endswith(';') or stripped.endswith('};')):
            members.append(cur)
            cur = []
    trailing = cur
    return dict(raw=raw, nl=nl, lines=lines, open_line=open_line, close_line=close_line,
                members=members, trailing=trailing)


NAME_RE = re.compile(r'([A-Za-z_][A-Za-z0-9_]*)\s*(?:<[^>]*>)?\s*(?:\(|=>|\{|=|;|$)')


def member_name(lines, idxs):
    for i in idxs:
        s = lines[i].strip()
        if not s or s.startswith('//') or s.startswith('[') or s.startswith('#'):
            continue
        s = re.sub(r'\[[^\]]*\]', '', s)
        if s.startswith('{') or s.startswith('}'):
            continue
        head = s.split('(')[0] if '(' in s else s.split('=')[0].split('{')[0].split(';')[0]
        toks = head.replace('>', '> ').split()
        if not toks:
            continue
        if 'operator' in toks:
            return 'operator'
        name = toks[-1]
        if s.lstrip().startswith(('class ', 'struct ', 'enum ', 'interface ')) or any(
                t in ('class', 'struct', 'enum', 'interface', 'record') for t in toks[:-1]):
            return name
        return name.strip(',')
    return '?'


def cmd_list(path):
    p = parse(path)
    seen = {}
    for m in p['members']:
        name = member_name(p['lines'], m)
        seen[name] = seen.get(name, 0) + 1
        tag = name if seen[name] == 1 else f'{name}#{seen[name]}'
        print(f'L{m[0] + 1:5d}-{m[-1] + 1:5d} {len(m):4d}  {tag}')
    print(f'class body L{p["open_line"] + 1}-{p["close_line"] + 1}; trailing {len(p["trailing"])}')


def header_info(lines, open_line):
    """usings, namespace y declaracion de la clase (para escribir el partial)."""
    usings = [l for l in lines[:open_line] if l.startswith('using ')]
    ns = next((l for l in lines[:open_line] if l.startswith('namespace ')), None)
    decl_idx = open_line - 1
    while not re.search(r'\bclass\s', lines[decl_idx]):
        decl_idx -= 1
    decl = lines[decl_idx]
    m = re.search(r'class\s+([A-Za-z_][A-Za-z0-9_]*)', decl)
    return usings, ns, decl, decl_idx, m.group(1)


def cmd_split(path, plan_path):
    p = parse(path)
    lines = p['lines']
    plan = json.load(io.open(plan_path, encoding='utf-8'))
    seen = {}
    by_key = {}
    for m in p['members']:
        name = member_name(lines, m)
        seen[name] = seen.get(name, 0) + 1
        key = name if seen[name] == 1 else f'{name}#{seen[name]}'
        by_key[key] = m
        by_key[f'L{m[0] + 1}'] = m
    usings, ns, decl, decl_idx, cls = header_info(lines, p['open_line'])
    if ' partial ' not in decl:
        new_decl = decl.replace('class ', 'partial class ', 1)
        lines[decl_idx] = new_decl
    moved = set()
    outputs = {}
    for suffix, spec in plan.items():
        chunk = []
        keys = []
        for key in spec['members']:
            rm = re.match(r'L(\d+)\.\.L(\d+)$', key)
            if rm:
                lo, hi = int(rm.group(1)), int(rm.group(2))
                keys.extend(f'L{m[0] + 1}' for m in p['members'] if lo <= m[0] + 1 <= hi)
            else:
                keys.append(key)
        for key in keys:
            if key not in by_key:
                sys.exit(f'miembro no encontrado: {key}')
            m = by_key[key]
            # Los SyncVar no se mueven: con partial, el orden de los campos entre archivos lo
            # decide el compilador, y cliente y DS tienen que serializarlos en el mismo orden.
            if any(re.search(r'\[SyncVar|\bSync(List|Dictionary|HashSet|SortedSet)<', lines[i]) for i in m):
                print('queda en el principal (SyncVar):', key)
                continue
            if m[0] in moved:
                sys.exit(f'repetido: {key}')
            moved.add(m[0])
            body = [lines[i] for i in m]
            # sacar lineas en blanco del principio
            while body and not body[0].strip():
                body.pop(0)
            chunk.append(body)
        outputs[suffix] = (spec.get('doc', ''), chunk)
    # escribir el principal sin los movidos
    removed = set()
    for m in p['members']:
        if m[0] in moved:
            removed.update(m)
    kept = [l for i, l in enumerate(lines) if i not in removed]
    # colapsar 3+ lineas en blanco seguidas
    out = []
    for l in kept:
        if not l.strip() and len(out) >= 2 and not out[-1].strip() and not out[-2].strip():
            continue
        out.append(l)
    # limpiar blanco justo antes del cierre de clase
    text = '\n'.join(out)
    text = re.sub(r'\n\s*\n(\s*}\s*\n\s*}\s*\n?$)', r'\n\1', text)
    nl = p['nl']
    io.open(path, 'w', encoding='utf-8', newline='').write(text.replace('\n', nl))

    base_dir = os.path.dirname(path)
    indent = re.match(r'\s*', decl).group(0)
    for suffix, (doc, chunk) in outputs.items():
        fn = os.path.join(base_dir, f'{cls}.{suffix}.cs')
        body = []
        for i, b in enumerate(chunk):
            if i:
                body.append('')
            body.extend(b)
        decl_line = indent + re.sub(r'\s*:\s*[^{]*$', '', 'partial class ' + cls)
        # conservar modificador de acceso
        access = re.match(r'\s*((?:public|internal|private|protected)\s+)?', decl).group(1) or ''
        decl_line = f'{indent}{access}partial class {cls}'
        txt = []
        txt.extend(usings)
        txt.append('')
        if ns:
            txt.append(ns)
            txt.append('{')
        if doc:
            txt.append(f'{indent}// {doc}')
        txt.append(decl_line)
        txt.append(indent + '{')
        txt.extend(body)
        txt.append(indent + '}')
        if ns:
            txt.append('}')
        io.open(fn, 'w', encoding='utf-8', newline='').write(('\n'.join(txt) + '\n').replace('\n', nl))
        meta = fn + '.meta'
        if not os.path.exists(meta):
            io.open(meta, 'w', newline='\n').write(f'fileFormatVersion: 2\nguid: {uuid.uuid4().hex}\n')
        print('escrito', fn, sum(len(b) for b in chunk), 'lineas')


def cmd_verificar(path):
    """Compara las lineas de la clase (principal + partials) contra la version de HEAD."""
    import subprocess, collections, glob
    path = os.path.abspath(path)
    top = subprocess.run(['git', 'rev-parse', '--show-toplevel'], capture_output=True, text=True,
                         cwd=os.path.dirname(path)).stdout.strip()
    rel = os.path.relpath(path, top).replace('\\', '/')
    orig = subprocess.run(['git', '-C', top, 'show', 'HEAD:' + rel], capture_output=True).stdout.decode('utf-8-sig')

    def body(t):
        return collections.Counter(
            l.strip() for l in t.replace('\r\n', '\n').split('\n')
            if l.strip() and not l.strip().startswith('using ') and l.strip() not in ('{', '}')
            and 'class ' not in l and not l.strip().startswith('namespace ')
            and not l.strip().startswith('// '))

    now = collections.Counter()
    for f in [path] + glob.glob(path[:-3] + '.*.cs'):
        now += body(io.open(f, encoding='utf-8-sig').read())
    o = body(orig)
    faltan, sobran = dict(o - now), dict(now - o)
    print('faltan:', faltan)
    print('sobran:', sobran)
    sys.exit(1 if faltan or sobran else 0)


if __name__ == '__main__':
    if sys.argv[1] == 'list':
        cmd_list(sys.argv[2])
    elif sys.argv[1] == 'verificar':
        cmd_verificar(sys.argv[2])
    else:
        cmd_split(sys.argv[2], sys.argv[3])
