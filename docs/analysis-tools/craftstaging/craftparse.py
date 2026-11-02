# Independent .craft parser for Q-01 corpus statistics (clean-room: reads data bytes only).
import sys, os, glob, json, collections

def parse(path):
    raw = open(path, 'rb').read().decode('utf-8-sig', errors='replace')
    lines = raw.replace('\r', '').split('\n')
    root = {'name': '__root__', 'children': [], 'pairs': []}
    stack = [root]
    pending_name = None
    for ln in lines:
        s = ln.strip()
        if not s:
            continue
        if s == '{':
            node = {'name': pending_name if pending_name else '?', 'children': [], 'pairs': []}
            stack[-1]['children'].append(node)
            stack.append(node)
            pending_name = None
            continue
        if s == '}':
            if len(stack) > 1:
                stack.pop()
            continue
        if '=' in s:
            k, _, v = s.partition('=')
            v = v.split('//', 1)[0].strip()
            stack[-1]['pairs'].append((k.strip(), v))
            pending_name = None
            continue
        # node header (possibly with trailing comment)
        name = s.split('//', 1)[0].strip()
        if name.endswith('{'):
            name = name[:-1].strip()
            node = {'name': name, 'children': [], 'pairs': []}
            stack[-1]['children'].append(node)
            stack.append(node)
            pending_name = None
        else:
            pending_name = name
    return root

def parts_of(root):
    return [c for c in root['children'] if c['name'] == 'PART']

def getall(node, key):
    return [v for k, v in node['pairs'] if k == key]

def get1(node, key, default=None):
    vals = getall(node, key)
    return vals[0] if vals else default
