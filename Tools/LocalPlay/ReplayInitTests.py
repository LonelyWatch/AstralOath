"""Pure PowerShell fixtures. Never opens MySQL or starts/stops a game service."""
import hashlib
import json
from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT=Path(__file__).resolve().parents[2]
PS=ROOT/'.tools/powershell/pwsh.exe'
SCRIPT=ROOT/'Tools/LocalPlay/InitReplayQA.ps1'
BASE=ROOT/'.artifacts/battle-record-review/InitFixtures'

def quote(value):return "'"+str(value).replace("'","''")+"'"

class InitTests(unittest.TestCase):
    def setUp(self):
        BASE.mkdir(parents=True,exist_ok=True)
        self.temp=tempfile.TemporaryDirectory(dir=BASE);self.root=Path(self.temp.name)
    def tearDown(self):self.temp.cleanup()
    def ps(self,source,success=True):
        code="$ErrorActionPreference='Stop'; . "+quote(SCRIPT)+"; "+source
        r=subprocess.run([str(PS),'-NoProfile','-NonInteractive','-Command',code],capture_output=True,text=True,encoding='utf-8',timeout=25)
        if success:self.assertEqual(0,r.returncode,r.stderr[-1600:])
        else:self.assertNotEqual(0,r.returncode)
        return r.stdout.strip()
    def release(self,name,version,archive,baseline='c'*32):
        root=self.root/name;root.mkdir()
        identity={'archiveId':archive,'baselineId':baseline,'platform':'StandaloneWindows64','architecture':'x64','presentationContract':1,'packageVersion':f'foundation-{version}','presentationPackage':'ReplayArchive'}
        payload=json.dumps(identity).encode();(root/'ReplayIdentity.json').write_bytes(payload)
        manifest={'version':version,'protocolVersion':1,'schemaVersion':3,'files':[{'path':'ReplayIdentity.json','size':len(payload),'sha256':hashlib.sha256(payload).hexdigest()},
            {'path':'yooasset/Foundation/Foundation.version','size':1,'sha256':'0'*64},
            {'path':'yooasset/ReplayArchive/ReplayArchive.version','size':1,'sha256':'0'*64}]}
        (root/'manifest.json').write_text(json.dumps(manifest),encoding='utf-8');return root

    def test_dot_source_has_no_process_database_or_network_side_effects(self):
        self.ps("function global:Start-Process{throw 'NO_START'}; function global:Stop-Process{throw 'NO_STOP'}; function global:Get-NetTCPConnection{throw 'NO_LISTENER'}; function global:Invoke-RestMethod{throw 'NO_HTTP'}; . "+quote(SCRIPT)+"; if(!(Get-Command Assert-ReplayQaTarget)){throw 'Missing guards'}")

    def test_only_new_qa_database_and_fixed_loopback_port_are_allowed(self):
        self.ps("Assert-ReplayQaTarget ('replay_qa_'+'a'*32) 7855 '127.0.0.1'")
        for db,port,host in [('astraloath_uid_20261128',7855,'127.0.0.1'),('replay_qa_'+'a'*32,7852,'127.0.0.1'),('replay_qa_'+'a'*32,7728,'127.0.0.1'),('replay_qa_'+'a'*32,7855,'0.0.0.0'),('replay_qa_abc',7855,'127.0.0.1')]:
            with self.subTest(db=db,port=port,host=host):self.ps(f"Assert-ReplayQaTarget {quote(db)} {port} {quote(host)}",False)

    def test_connection_is_rewritten_before_any_open_and_credentials_do_not_escape(self):
        out=self.ps("$s=New-ReplayQaSettings 'Server=127.0.0.1;Port=3307;Database=astraloath_uid_20261128;User ID=runtime;Password=runtime-secret' @{user='qaadmin';password='admin-secret'} ('replay_qa_'+'a'*32) ('b'*32) 'D:/Dotnet/dotnet.exe'; $b=[Data.Common.DbConnectionStringBuilder]::new();$b.set_ConnectionString($s['ConnectionStrings__MySql']); if($b.get_Item('database') -cne ('replay_qa_'+'a'*32) -or $b.get_Item('User ID') -cne 'qaadmin' -or $s.Server__Port -cne '7855' -or $s.BattleReplay__PresentationArchiveId -cne ('b'*32)){throw 'Wrong rewrite'}; 'safe'")
        self.assertEqual('safe',out);self.assertNotIn('secret',out)

    def test_create_statement_is_one_unique_database_without_drop_or_main(self):
        out=self.ps("New-ReplayQaCreateSql ('replay_qa_'+'d'*32)")
        self.assertTrue(out.startswith('CREATE DATABASE `replay_qa_'));self.assertNotIn('DROP',out);self.assertNotIn('astraloath',out);self.assertNotIn(';',out)
        self.ps("New-ReplayQaCreateSql 'main`; DROP DATABASE main'",False)

    def test_candidate_app_version_is_020_in_actual_launch_settings(self):
        self.ps("$s=New-ReplayQaSettings 'Server=127.0.0.1;Port=3307;Database=main' @{user='qaadmin';password='admin-secret'} ('replay_qa_'+'a'*32) ('b'*32) 'D:/Dotnet/dotnet.exe';if($s.Entry__MinimumAppVersion -cne '0.2.0'){throw 'Wrong candidate version'}")

    def test_source_pair_requires_seed59_final60_same_mother_and_signed_identity_hash(self):
        seed=self.release('Seed',59,'a'*32);final=self.release('Final',60,'b'*32)
        self.assertEqual('a'*32,self.ps("(Get-ReplayQaReleasePair "+quote(seed)+" "+quote(final)+").seedArchive"))
        for name,version,archive,baseline in [('WrongVersion',61,'d'*32,'c'*32),('OtherMother',60,'d'*32,'e'*32),('SameId',60,'a'*32,'c'*32)]:
            bad=self.release(name,version,archive,baseline)
            self.ps("Get-ReplayQaReleasePair "+quote(seed)+" "+quote(bad),False)
        (final/'ReplayIdentity.json').write_text('{}',encoding='utf-8')
        self.ps("Get-ReplayQaReleasePair "+quote(seed)+" "+quote(final),False)

    def test_owned_process_requires_pid_start_exe_exact_dll_command_and_listener(self):
        setup="$r=@{pid=1234;startUtcTicks='123456789012345678';executable='D:/Dotnet/dotnet.exe';dll='D:/Publish/AstralOath.Server.dll'};$c=@{pid=1234;startUtcTicks='123456789012345678';executable='D:/Dotnet/dotnet.exe';commandLine='\"D:/Dotnet/dotnet.exe\" \"D:/Publish/AstralOath.Server.dll\"'};"
        self.ps(setup+"Assert-ReplayQaOwner $r $c 1234")
        for mutation in ["$c.pid=1235;","$c.startUtcTicks='123456789012345679';","$c.executable='D:/Other/dotnet.exe';","$c.commandLine+=' migrate';"]:
            self.ps(setup+mutation+"Assert-ReplayQaOwner $r $c 1234",False)
        self.ps(setup+"Assert-ReplayQaOwner $r $c 4321",False)

    def test_output_rejects_existing_directory_and_workspace_root(self):
        self.ps("Assert-ReplayQaOutput "+quote(self.root/'Pending')+" -RequireNew")
        self.ps("Assert-ReplayQaOutput "+quote(self.root)+" -RequireNew",False)
        self.ps("Assert-ReplayQaOutput "+quote(ROOT)+" -RequireNew",False)

    def test_private_folder_has_protected_acl_without_broad_access(self):
        folder=self.root/'Private'
        out=self.ps("New-ReplayQaPrivate "+quote(folder)+"; $acl=Get-Acl -LiteralPath "+quote(folder)+"; if(!$acl.AreAccessRulesProtected){throw 'Inherited secret ACL'}; if(@($acl.Access | Where-Object { $_.IdentityReference.Value -match 'Everyone|Users$|Authenticated Users' }).Count){throw 'Broad secret access'}; 'protected'")
        self.assertEqual('protected',out)

    def test_verified_pair_rechecks_identity_after_the_signature_verifier_returns(self):
        seed=self.release('Seed',59,'a'*32);final=self.release('Final',60,'b'*32)
        stable="function Invoke-ReplayQaReleaseVerify { param($Release,$Key) }; Get-ReplayQaVerifiedPair "+quote(seed)+" "+quote(final)+" 'fixture-key' | Out-Null"
        self.ps(stable)
        mutation="function Invoke-ReplayQaReleaseVerify { param($Release,$Key) if($Release -eq "+quote(final)+"){[IO.File]::WriteAllText((Join-Path $Release 'ReplayIdentity.json'),'{}')} }; Get-ReplayQaVerifiedPair "+quote(seed)+" "+quote(final)+" 'fixture-key'"
        self.ps(mutation,False)

    def test_database_aliases_and_main_credentials_cannot_survive_rewrite(self):
        self.ps("$s=New-ReplayQaSettings 'Server=127.0.0.1;Port=3307;Database=main;Initial Catalog=other;Uid=runtime;Pwd=secret' @{user='qaadmin';password='admin-secret'} ('replay_qa_'+'a'*32) ('b'*32) 'D:/Dotnet/dotnet.exe';$b=[Data.Common.DbConnectionStringBuilder]::new();$b.set_ConnectionString($s['ConnectionStrings__MySql']);if($b.ContainsKey('initial catalog') -or $b.ContainsKey('uid') -or $b.ContainsKey('pwd') -or $b.get_Item('database') -cne ('replay_qa_'+'a'*32)){throw 'Aliases survived'}")

    def test_admin_quoted_or_semicolon_passwords_are_rejected_without_logging(self):
        for password in ['quoted"value','semi;colon','space value']:
            out=self.ps("New-ReplayQaSettings 'Server=127.0.0.1;Port=3307;Database=main' @{user='qaadmin';password="+quote(password)+"} ('replay_qa_'+'a'*32) ('b'*32) 'D:/Dotnet/dotnet.exe'",False)
            self.assertNotIn(password,out)

    def test_alternate_mysql_hosts_are_rejected_and_only_canonical_fields_are_carried(self):
        for name in ['address','addr','network address']:
            self.ps("New-ReplayQaSettings "+quote('Server=127.0.0.1;Port=3307;Database=main;'+name+'=other-host')+" @{user='qaadmin';password='admin-secret'} ('replay_qa_'+'a'*32) ('b'*32) 'D:/Dotnet/dotnet.exe'",False)
        self.ps("$s=New-ReplayQaSettings 'Server=127.0.0.1;Port=3307;Database=main;InitialCatalog=other;ApplicationName=untrusted' @{user='qaadmin';password='admin-secret'} ('replay_qa_'+'a'*32) ('b'*32) 'D:/Dotnet/dotnet.exe';$b=[Data.Common.DbConnectionStringBuilder]::new();$b.set_ConnectionString($s['ConnectionStrings__MySql']);if($b.Count -ne 5 -or $b.ContainsKey('InitialCatalog') -or $b.ContainsKey('ApplicationName')){throw 'Inherited noncanonical connection fields'}")

    def test_owned_migrator_cleanup_requires_the_exact_migrate_suffix(self):
        setup="$r=@{pid=1234;startUtcTicks='123456789012345678';executable='D:/Dotnet/dotnet.exe';dll='D:/Publish/AstralOath.Server.dll';argumentSuffix='migrate'};$c=@{pid=1234;startUtcTicks='123456789012345678';executable='D:/Dotnet/dotnet.exe';commandLine='\"D:/Dotnet/dotnet.exe\" \"D:/Publish/AstralOath.Server.dll\" migrate'};"
        self.ps(setup+"Assert-ReplayQaOwner $r $c 0")
        self.ps(setup+"$c.commandLine+=' extra';Assert-ReplayQaOwner $r $c 0",False)

    def test_publish_seal_covers_dependencies_data_and_the_exact_file_set(self):
        publish=self.root/'Publish';publish.mkdir();(publish/'Data').mkdir()
        (publish/'AstralOath.Server.dll').write_bytes(b'server')
        dependency=publish/'AstralOath.Shared.dll';dependency.write_bytes(b'shared')
        data=publish/'Data'/'Equipment.json';data.write_text('{}',encoding='utf-8')
        command="$seal=@(Get-ReplayQaPublishSeal "+quote(publish)+");Assert-ReplayQaPublish "+quote(publish)+" $seal;if($seal.Count -ne 3 -or $seal[0].path -cne 'AstralOath.Server.dll' -or $seal[2].path -cne 'Data/Equipment.json'){throw 'Seal paths not complete/sorted'};"
        self.ps(command)
        for operation in ["[IO.File]::WriteAllText("+quote(dependency)+",'different');", "[IO.File]::WriteAllText("+quote(data)+",'[]');", "[IO.File]::WriteAllText("+quote(publish/'Added.dll')+",'added');"]:
            dependency.write_bytes(b'shared');data.write_text('{}',encoding='utf-8');(publish/'Added.dll').unlink(missing_ok=True)
            self.ps(command+operation+"Assert-ReplayQaPublish "+quote(publish)+" $seal",False)
        (publish/'Added.dll').unlink(missing_ok=True)
        self.ps(command+"[IO.File]::Delete("+quote(data)+");Assert-ReplayQaPublish "+quote(publish)+" $seal",False)

if __name__=='__main__':unittest.main()
