"""Copy prepared assets into feature-owned folders. Existing files are never overwritten.
Run: python Tools/import-prepared-assets.py --source D:/TaiNguyen/AlgoVenture_Unity_Assets
The Unity Editor importer owns .meta files and sprite settings.
"""
import argparse
import hashlib
import json
import shutil
from pathlib import Path

project = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser()
parser.add_argument('--source', type=Path, default=Path('D:/TaiNguyen/AlgoVenture_Unity_Assets'))
args = parser.parse_args()
copied = []
def copy(source, destination):
    destination = project / destination
    destination.parent.mkdir(parents=True, exist_ok=True)
    if not destination.exists():
        shutil.copyfile(source, destination)
        copied.append(destination.relative_to(project).as_posix())
    return destination

for source_pack, feature, label in [('02_Home_Auth', 'Entry', 'Entry'), ('01_Map', 'WorldMap', 'WorldMap')]:
    source = args.source / source_pack
    manifest = json.loads((source / '00_Documentation/AssetManifest.json').read_text(encoding='utf-8'))
    index = project / f'Assets/_AlgoVenture/Features/{feature}/Art/ImportManifest.json'
    existing_records = {
        item['id']: item for item in json.loads(index.read_text(encoding='utf-8'))['assets']
    } if index.exists() else {}
    records = []
    for asset in manifest['assets']:
        if not asset.get('png'):
            continue
        asset_path = f'Assets/_AlgoVenture/Features/{feature}/Art/Sprites/{asset["id"]}.png'
        local = existing_records.get(asset['id'], {})
        if local.get('pixelsPerUnit') and local['exportScale'] > asset.get('pngScale', 1):
            if not (project / asset_path).is_file():
                raise RuntimeError(f'Missing high-density sprite: {asset_path}')
            records.append(local)
            continue
        copied_path = copy(source / asset['png'], asset_path)
        settings = asset.get('unity', {})
        records.append({'id': asset['id'], 'assetPath': asset_path,
                        'borderPixels': settings.get('borderPixels', [0, 0, 0, 0]),
                        'exportScale': asset.get('pngScale', 1),
                        'imageType': settings.get('imageType', 'Simple')})
        if hashlib.sha256(copied_path.read_bytes()).hexdigest() != hashlib.sha256((source / asset['png']).read_bytes()).hexdigest():
            raise RuntimeError(f'Asset was edited locally; preserved file differs from source: {asset_path}')
    if not index.exists():
        index.parent.mkdir(parents=True, exist_ok=True)
        index.write_text(json.dumps({'sourcePack': source_pack, 'assets': records}, ensure_ascii=False, indent=2)+'\n', encoding='utf-8')
    for file in ('AssetManifest.json', 'AssetManifest.csv', 'UI_Text.csv', 'LayoutReference.json', 'SceneAssembly.md'):
        if (source / '00_Documentation' / file).exists():
            copy(source / '00_Documentation' / file, f'Documentation/AssetSources/{label}/{file}')
    for file in (source / '99_Licenses').iterdir():
        if file.is_file(): copy(file, f'Documentation/Licenses/{label}/{file.name}')

for name in ('Nunito-700.ttf', 'Nunito-850.ttf', 'Nunito-900.ttf', 'Nunito-1000.ttf', 'Nunito-Variable.ttf'):
    copy(args.source / '02_Home_Auth/07_Fonts' / name, f'Assets/_AlgoVenture/Shared/Fonts/Source/{name}')
copy(args.source / '01_Map/08_Audio/Map_SFX_tap.wav', 'Assets/_AlgoVenture/Shared/Audio/Clips/UI_Tap.wav')
source_catalog = json.loads((args.source / '01_Map/00_Documentation/TopicCatalog.json').read_text(encoding='utf-8'))
topics = [{'id': t['id'], 'title': t['name'], 'lessons': [
    {'id': l['id'], 'title': l['label'], 'branch': b['name'], 'prerequisites': l['prerequisites']}
    for b in t['branches'] for l in b['lessons']]} for t in source_catalog]
seed = project / 'Assets/_AlgoVenture/Features/WorldMap/Data/CurriculumSeed.json'
seed.parent.mkdir(parents=True, exist_ok=True)
if not seed.exists(): seed.write_text(json.dumps({'topics': topics}, ensure_ascii=False, indent=2)+'\n', encoding='utf-8')

folders = {
    'Assets/_AlgoVenture/Features/Learning/Data': 'Dữ liệu bài học (ScriptableObject). Mỗi thuật toán có config; không ghi tiến trình người chơi vào asset.',
    'Assets/_AlgoVenture/Features/Learning/Prefabs': 'Prefab gameplay: board, node/card/tile, HUD, panel kết quả. Tổ chức thêm theo thuật toán khi triển khai.',
    'Assets/_AlgoVenture/Features/Learning/Art': 'Sprite/animation chỉ dùng trong bài học. Asset dùng ở nhiều tính năng chuyển vào Shared.',
    'Assets/_AlgoVenture/Features/Learning/Runtime/Algorithms': 'Logic thuật toán thuần C# thuộc Core nếu cần dùng chung; component điều khiển board và animation đặt theo bài học ở đây.',
    'Assets/_AlgoVenture/Shared/VFX': 'Prefab hiệu ứng dùng lại: confetti, highlight, phần thưởng. Pool các hiệu ứng xuất hiện thường xuyên sau khi đã đo Profiler.',
    'Assets/_AlgoVenture/Shared/Audio/Mixers': 'AudioMixer cho Music/SFX/UI khi bổ sung nhạc. Starter hiện có kênh UI và clip Tap.',
    'Assets/_AlgoVenture/Shared/UI/Animations': 'AnimationClip/AnimatorController cho UI cần author trong Editor. ButtonFeedback hiện xử lý phản hồi nhấn đơn giản.',
    'Assets/_AlgoVenture/Tests/PlayMode': 'Smoke/integration test cho scene, input, pause/resume và gameplay thật. Kiểm tra khởi động ban đầu được ghi trong Documentation/Validation.md.',
    'Assets/ThirdParty': 'Asset/package bên thứ ba ngoài UPM; giữ namespace và giấy phép của nhà cung cấp. Không đặt code riêng của game vào đây.'
}
for directory, text in folders.items():
    p = project / directory
    p.mkdir(parents=True, exist_ok=True)
    if not (p/'README.md').exists(): (p/'README.md').write_text(text+'\n', encoding='utf-8')

report = {'copiedFiles': len(copied), 'spriteCount': sum(len(json.loads((project / f'Assets/_AlgoVenture/Features/{f}/Art/ImportManifest.json').read_text(encoding='utf-8'))['assets']) for f in ['Entry','WorldMap']),
          'topics': len(topics), 'lessons': sum(len(t['lessons']) for t in topics)}
out = project / '_Artifacts/Validation/AssetImport.json'
out.parent.mkdir(parents=True, exist_ok=True)
out.write_text(json.dumps(report, indent=2)+'\n', encoding='utf-8')
print(json.dumps(report))
