"""Offline project acceptance for replacing missing Python base interpreters.
Uses existing application code; writes only to a temporary directory. No API or DB calls.
"""
import base64, importlib, json, os, sys, tempfile, threading, unittest, urllib.request
from pathlib import Path
from unittest.mock import patch

case, project = sys.argv[1], Path(sys.argv[2]).resolve()
sys.path.insert(0,str(project)); os.chdir(project)
os.environ['PYTHONDONTWRITEBYTECODE']='1'

with tempfile.TemporaryDirectory(prefix='envmanager-recovery-') as scratch:
    tmp=Path(scratch)
    if case=='english':
        suite=unittest.defaultTestLoader.loadTestsFromNames(['test_explanation_parser','test_file_backup_manager','test_simplification_engine','test_explanation_simplifier_integration'])
        result=unittest.TextTestRunner(verbosity=1).run(suite)
        assert result.wasSuccessful(), 'Existing offline project tests failed'
        evidence={'tests':result.testsRun}
    elif case=='seeeng':
        module=importlib.import_module('word_sync')
        doc=project/'reference/新概念1-4册英语单词汇总.docx'
        assert doc.exists(), 'Project reference document missing'
        books=module.parse_word_document_complete(str(doc))
        assert sum(map(len,books.values()))>0
        files=module.generate_excel_files(books,str(tmp))
        assert files
        from openpyxl import load_workbook
        rows=0
        for file in files:
            book=load_workbook(file,read_only=True);rows+=book.active.max_row-1;book.close()
        assert rows==sum(map(len,books.values()))
        evidence={'generatedWorkbooks':len(files),'wordRows':rows,'scope':'real project Word input -> Excel output, temporary destination'}
    elif case=='voice':
        module=importlib.import_module('word_tts_generator_british')
        payload=b'ID3\x04\x00\x00envmanager-test-audio'
        class Response:
            status_code=200
            def json(self):return {'data':base64.b64encode(payload).decode('ascii')}
        def local_response(url,data,headers):
            body=json.loads(data)
            assert body['request']['text']=="o'clock" and body['request']['reqid']
            return Response()
        with patch.object(module.requests,'post',side_effect=local_response) as post:
            audio=module.generate_audio("o'clock")
            assert audio==payload and post.call_count==1
        # The app formats output paths relative to cwd; keep the temporary output on that volume.
        os.chdir(tmp)
        assert module.save_audio_file(audio,"o'clock",str(tmp))
        assert module.word_exists("o'clock",str(tmp))
        assert Path(module.get_word_filepath("o'clock",str(tmp))).read_bytes()==payload
        assert module.safe_filename('a/b')=='a_b'
        evidence={'scope':'current TTS request construction, mocked response decode and audio file storage; no external TTS or DB calls',
                  'legacyTests':'test_british_tts_generator imports removed load_problem_words; this is a source/test mismatch, not an interpreter failure'}
    elif case=='snake':
        os.environ['SDL_VIDEODRIVER']='dummy';os.environ['SDL_AUDIODRIVER']='dummy';os.environ['PYGAME_HIDE_SUPPORT_PROMPT']='1'
        game=importlib.import_module('snake_game')
        snake=[(100,100),(80,100),(60,100)]
        food=game.random_food(snake);assert food not in snake
        game.draw_snake(snake);game.draw_food(food);game.show_text('environment smoke',(0,0))
        game.pygame.display.flip();game.pygame.event.post(game.pygame.event.Event(game.pygame.QUIT))
        try:game.main()
        except SystemExit as ex:assert ex.code in (None,0)
        evidence={'scope':'real game initializes, renders a frame, enters main loop and handles normal quit; dummy display/audio'}
    elif case=='canvas':
        for name in ['USER','CANVAS','OUTPUT','DATA','UPLOADS','ASSETS','WORKFLOWS']:os.environ['AIC_'+name+'_DIR']=str(tmp/name.lower())
        os.environ['LOCALAPPDATA']=str(tmp/'local-appdata')
        import requests, PIL.Image, cv2, scenedetect
        module=importlib.import_module('server')
        server=module.QuietThreadingTCPServer(('127.0.0.1',0),module.Handler)
        worker=threading.Thread(target=server.serve_forever,daemon=True);worker.start()
        try:
            with urllib.request.urlopen(f'http://127.0.0.1:{server.server_address[1]}/index.html',timeout=10) as response:
                content=response.read();assert response.status==200 and b'<html' in content.lower()
        finally:server.shutdown();server.server_close();worker.join(timeout=5)
        image=tmp/'image.png';PIL.Image.new('RGB',(24,24),'white').save(image);assert cv2.imread(str(image)).shape==(24,24,3)
        evidence={'scope':'real local HTTP handler serves the application, image dependencies read/write; no update thread, login, or paid model API calls'}
    elif case=='yanshou':
        sys.path.insert(0,str(project/'数据库设计'))
        from src.sql_parser import SQLParser
        from src.document_generator import DocumentGenerator
        from src.function_mapper import FunctionMapper
        from docx import Document
        sql=next((project/'参考文档').glob('*.sql'))
        schema=SQLParser().parse_sql_file(str(sql));assert schema['tables']
        mapping=FunctionMapper({}).generate_function_mapping_report(schema)
        output=tmp/'数据库设计验证.docx'
        saved=DocumentGenerator(str(output)).generate_complete_document(schema,mapping)
        assert saved and output.exists()
        document=Document(str(output));assert document.paragraphs and document.tables
        evidence={'tablesParsed':len(schema['tables']),'documentTables':len(document.tables),'scope':'real SQL source parsed into a temporary design document; no live database connection'}
    else:raise ValueError(case)
    os.chdir(project)
print(json.dumps({'case':case,'python':sys.version.split()[0],'executable':sys.executable,'result':'PASS','evidence':evidence},ensure_ascii=False))
