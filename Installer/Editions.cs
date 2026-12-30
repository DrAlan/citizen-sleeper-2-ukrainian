using System;
using System.IO;
using System.Linq;

namespace SetupUA
{
    // Hashes from the preserved project archives. Match complete pairs, since
    // some revisions reuse a UI or story file from another revision.
    internal sealed class Edition
    {
        internal readonly string Name, Story, UI;
        Edition(string name, string story, string ui) { Name=name; Story=story; UI=ui; }
        internal static readonly Edition[] All = new Edition[] {
            new Edition("Гекспорт 1", "83577832f7860aa21d0ad39c7e44bca0b3fc96a503629edbc2f2a90591e602e4", "a77761b1fc4d49ba2a3bde72c8a200e70ad566a890beb1a02ef4eef220fcaf04"),
            new Edition("Гекспорт 1a", "29c9fc7e9672e4f53ced1ef7ffaeafa6cae2f8ffc558328515716e2d6dd6cfa6", "18f2e70bf6097970151cd250f38bb74f27058c10933e3d688f6edda87eb5d863"),
            new Edition("Гекспорт 2", "5888b14b54d10ed11234d20a95692d120f48dd9a5e48559fc7afaa109221a237", "2fd88e2397316012fb74fbe6caabae0954612fa99ca16c75e88293b88093f4e2"),
            new Edition("Гекспорт 2a", "c91f6e49cfbb54276f221fb83af1fab4e2ba3eff6bf357c99b84492fa7547c6d", "2fd88e2397316012fb74fbe6caabae0954612fa99ca16c75e88293b88093f4e2"),
            new Edition("Гекспорт 2b", "7959ad697b780d5b301e13c34be650ed0da8c42a0e1524a409bfd2d1f0293f2c", "26a86fdf9fc1f9047721190464f2ef8e6d85ef89e1566b851aee5d7686f8121f"),
            new Edition("Гекспорт 2c", "f3fffcf0276213787af3937d8b9ec2373943389779d5adf6efc4cf904da4ae20", "26a86fdf9fc1f9047721190464f2ef8e6d85ef89e1566b851aee5d7686f8121f"),
            new Edition("Гекспорт 2d", "13a6405c291f66131b7e0551b59bbda815ad2e9f1bb4abb69c2fc20a1d0a52b4", "26a86fdf9fc1f9047721190464f2ef8e6d85ef89e1566b851aee5d7686f8121f"),
            new Edition("Гекспорт 3", "523cf844a631026c2b808d016c8b36466fa8be9b77c79d3876b091a9f57a5155", "987d04a7ea0349d34ac376f0921b597d434ec54d3be6d688b994e5ae8c44ea2a"),
            new Edition("Far Spindle 1", "d42545602f25e0cd08b1389b9817f4923cd07fffc2a135e31abe16e61cf2748e", "25e19fba168ab4923769d7420e5f4d30dc27087860274e32c7182029e57a41b5"),
            new Edition("Far Spindle 1a", "8e8036819a07e40e3a45d47f5660e2b59281f013ea243139a2caab80fa420a44", "25e19fba168ab4923769d7420e5f4d30dc27087860274e32c7182029e57a41b5"),
            new Edition("Far Spindle 2", "430dc64f1700838455d2265fbdf8b53c4f3a13ff252f53c0e683b28e63cbc942", "952ab0caec9227153d55ff456879466eaacdfd10d58c2bc03706269fe46413eb"),
            new Edition("Far Spindle 2a", "705b422291147e518a4ab0cd052c4b82c7ce63e43f746865641c8dcbeeac0e10", "26ad66d67c31c75c4045c597d49a6a9aff6adaea74701686f37f4c4e45f8c6dd"),
            new Edition("Far Spindle 2b", "8826384f62984bc8fca4f89babdb2c00ab3d83eed76a76f735ca48eb9dacfb37", "a4be4d6b50a950f52e26df7ea4699fcd034faa5af2b1f1c7fde6c7a654823ed7"),
            new Edition("Far Spindle 2c", "f37e7c02eb18908ab01e9678fe258b89af5b2405150d6d075576ee337e571b2c", "a4be4d6b50a950f52e26df7ea4699fcd034faa5af2b1f1c7fde6c7a654823ed7"),
            new Edition("Far Spindle 3", "d5eb9d2573aa7ccc1c20b6917db1c4a3bee34bdad76ddb90e31c41a10fac1fe0", "08205dda77d1f5004817f958bed203af292b30a4eca5f7e022bf0720842a45d2"),
            new Edition("Far Spindle 3a", "c0e1d8313e137475fd0edf7b25f45c5cb7f8be1acef2338c17174172a437aaed", "cb8d99de606b245580c526d6bf2e7b8a797b7166d456f72f2179512cdb2ceb46"),
            new Edition("Far Spindle 4", "c0a10312951f6b567dedade0c485cbf4646d80549704a6ee69222154d83bf237", "3a27a49bd87aac1ad16527d5d75a32256a77bcd288f48ae42a0a833212a700e1"),
            new Edition("Far Spindle 5", "8b391b80947440b94f6edf18387a89a05129003277ea687963cd541896fe3141", "b49bfbe219572c1fbf45bf4761d680a3c58bf67562cd4c51c1c6fcf92e594339"),
            new Edition("Far Spindle 6", "a84c1b1de420c3f3efe48bce67b4f8e0133645d2532c2b30927ca4411ba4d04f", "3c19322b459b7e53c24e5df4c12d3f236075c3731926f2cb6ee340a556caf61a"),
            new Edition("Far Spindle 6a", "b012af73816ea6d61bd31e4d579eda179f3624af7c058432f63ec06829c38fd2", "1fe504dabeb8cb462233dc005de90a77f9e770f872ac802724f9d5ce13926010"),
            new Edition("Far Spindle 6b", "5ac75512b769b08d28b68c3e66f1f2c9434498f21b344678264e879f42bb5a37", "4645d0447146a944d593d6e89c60c4f8c86b8c6d8e49023c36e05bb578ec071e"),
            new Edition("Far Spindle 6c", "4c4c28594100dd249923e095cb1e5ec948496205dbb557eebe7c389e21c86a14", "4cefd62c97339dfbaa961db49f453fa91b929f6704281d5858439a7cb517f50b"),
            new Edition("Far Spindle 7", "b0618d5657436954a5dd32009ef40b4652d9c1134c1ea70a26f335f4e140d758", "53cb2697ad6b02d4134c37a9ed8293358b918f8764964e306f6e45ccc3550f76"),
            new Edition("Far Spindle 8", "f90d005f98ae3962592feea48e835da947cb88b8816be4aee59db87b3ae2132b", "fb607752747b14da67fbf2d14c0cfe307b29ac93d326f9d511c9bcb62246e006"),
            new Edition("Far Spindle 9", "6b5acebc6b0a03f76e245d8e10ad8eac9128e5b00b4d1a99c09ada9d04a3f4a5", "3ac3216b1931e92993091e98314b86c71fca8574d3b473215c3b3ddfa8a0169e"),
            new Edition("Far Spindle 10", "4946a371a09afaccfc42ecf881c1228b74a6d321ac8eefd8d4c2e68736bbfab7", "24f8102dc90778a54e4a448792a20840eff10be437860855e579d2b34d1a23e1"),
            new Edition("Far Spindle 11", "7a806456fbe6e92830d00fb5be3a3fadd23fb540599d07155467d43a8fb3d00c", "314548c797d25d7b778006e906714fe9bf03aca0eb7d3f11434ad0c6c7c198ed"),
            new Edition("Far Spindle 12", "cf43f03db985e989efaf3f8a976be2b01577c33f29fb4988bc809952f709c1fc", "fc80b19edfa6268ba006854efe1e21a04aecb224fa34624634ba5b74fe217b6b"),
            new Edition("Far Spindle 13", "f0bbd4183e2b84771d70eb9a62f12cfabd7e400065c06cae9023e218bbc77179", "dd8bc2b9a52d0f4957edd0ea7596fa3534e19c0537e3353a647fb9a046d7912d"),
            new Edition("Far Spindle 14", "470337a7de51213565f47c15225815b0cec4db27aca994ff10504c3f2402294b", "fcd074f91d2a3a1d576fa4ea248f857df1e4bac8b33ff92b84bdd38a0c10e989"),
            new Edition("Far Spindle 15", "93929c5815df59cfd28cb9cebdf07c8cd49e4dc5ed63d9a62e3831a64031e7c4", "6b14a26008c7255dd557ae744a46bd66181ace6b025e0291546ad008b5676e36"),
            new Edition("Far Spindle 16", "a7a8a1490bad7f37dc0de7bc9e89a2b6d127155b27a12de079fdc9cff0fd8a28", "6b14a26008c7255dd557ae744a46bd66181ace6b025e0291546ad008b5676e36"),
            new Edition("Far Spindle 17", "a7a8a1490bad7f37dc0de7bc9e89a2b6d127155b27a12de079fdc9cff0fd8a28", "e176b090cba1582503abac5d7e0eec176f1656ee31757fd1a4d7c339ae83a856"),
            new Edition("Far Spindle 18", "a7a8a1490bad7f37dc0de7bc9e89a2b6d127155b27a12de079fdc9cff0fd8a28", "390d7a976176a1c933ece5249430ddd000275a3cbc475acd97dd1d3da503d658"),
            new Edition("Far Spindle 19", "5e1cd4ffafa0c08012312b5cf4508c14135f5aa067d05f5c8eb5460f4848ff6f", "87652ad31a266fdfba993a4b16a2df879767fd90b429843fc61fa72dfa9c6fc1"),
            new Edition("Far Spindle 20", "25f28ac2b1f240ecbc32cfc59d2a94e80523dcff21900555e42e5cce9cbd6849", "87652ad31a266fdfba993a4b16a2df879767fd90b429843fc61fa72dfa9c6fc1"),
            new Edition("Far Spindle 21", "b54dbad7c4c7699d2366b830169bfa78ad55322cf729af720f23b4136d8923ab", "e8d72ccc770e4518dd1e659ddea58ec43b300305c9f7556059edcea4db5205f5"),
            new Edition("Far Spindle 22", "e04084574f62119486fb03fff8ee35c07a8cb33c56049a70bdaa92af575c67ab", "16e8190107c16e6372df8c718ed8ac0d14b4878987d129cd4b39f7bf3ee5cdd1"),
            new Edition("Far Spindle 23", "e5a65426b9e73a8036a8586d109629d5855e6efdf10edadf739b19431ee94286", "90772cbab41879c0985f40a3880ffa8af105b145e2ab5981ca2739ef217b0f3f"),
            new Edition("Far Spindle 24", "b768f5ea993ed50d4a194454cf92b637629a4a90b3a69aca6f995f5ad20775ed", "ebcf627b7288426cab8fef01d809472f186bee182b1ef90493f4e1fb20ef4f49"),
            new Edition("Far Spindle 25", "c000d8655805e7de7196cc0a8a0201bb899c5efae20eb0470efab135af635099", "455dac7dd57ab429ce6990e806b728f0692c2b3c4b420d799f8d79c61a1627d7"),
            new Edition("Far Spindle 26", "684b3f4f2730003c91d6ce2acb396fce7c5797796e638a2073b0fd2e4b0a2a8f", "88a77bc3c067257af118067314007936db3835af6200144d12bcae4f0b84c7b8"),
            new Edition("Far Spindle 27", "c719061f9e215ccb1974b6f11036e8a21b4e4cc5eb81d6518ae828aeff3923d7", "361aa84218b5bad7223b611b3aaab7c304bcb8302b9bf4b16945c1c8d1da9d4e"),
            new Edition("Far Spindle 28", "2d4e35062b20440e3d9d48e778bfefc89d6dff09fd002a88b71cf941ef1eea28", "e05b9c659df0b7c497b97f38e8d23f44b5d1dd81a4f4d604c8633f79a3d4fe00"),
            new Edition("Far Spindle 29", "1ce5b910e96e5989829e1cdb54a2c05ed144982acd95addc4933e0c31878532a", "e2b6bba4b9167eee9ceade9563184000ffc8abe79a0791e40161458194d2c34f"),
            new Edition("Far Spindle 30", "2c428b7056bae45d0d10f163616e7b3a7c6cdfe80157af5914662e6c51fd49db", "7e083ed66ca408c71d482d7095710bdf9db27ab16ab20daa545e76735c5752ae"),
            new Edition("Far Spindle 31", "873de534cff999acf14931c4bfbfb10cf890a42ece7befec62aff05d4f9cc967", "6677444049251e86bcd4e8476198150eb90c7287ee1e682dd1e6e11b7a7328bf"),
            new Edition("Far Spindle 32", "63447f8449c8f115f14f785924a21957b11be94e55bde68849a685c3069cb05c", "26acb20797a2a481952948db653fb132c92b24cae4b9a68a5d1bdad20a0f781b"),
            new Edition("Far Spindle 33", "fbcf75523e199fdd2b2b8583ff69f8fecbcaebd269db9a2b58f74600d92b93d9", "32475d346a716a135bca9a327f3d04e6e148c1dfda2be34da71dd8e3b5fbddc2"),
            new Edition("Far Spindle 34", "2e94d10d3fce138d14a34f07a05ff7597c23efdd616c766629acb2fdaa2fe169", "1bc8c5dd56e79513a237e7f066ed01694293071f60f1e9d9bf8cf3b9b7fd50b0"),
            new Edition("Far Spindle 35", "38886029964bbb53ee8e36b3f3d2408424cc50fb7f1f269063638f883cdc87ab", "449240b021cbfed1d197333c499329b7dbd86707601b9f64601846e31aba11c3"),
            new Edition("Far Spindle 36", "3e5c57b72506d4a19947cce2f84c21de7016c4b0e945bd39ee59873e01dbb851", "9682fc6228452ac0a206634413bbd24f1a565e7e25a52434aea89e3c91b8ffef"),
            new Edition("Far Spindle 37", "315d92d9e6a847ebc8b2ff688aa8e8423245cd0c72321b136bcf7a46224d40ed", "2f8b3c773c5d5649ec2ac53513d1cac8d0feb8583f902038afbd46f96d20feae"),
            new Edition("Far Spindle 38", "730e45e101ae515a6aba7b3eb99ef53f2953bc92150531257440e4761c20ea96", "2f8b3c773c5d5649ec2ac53513d1cac8d0feb8583f902038afbd46f96d20feae"),
            new Edition("Far Spindle 39", "1a9f0028bf4e0f2c5fd6f1369b9182b2d646605a7e2ab31405a13c748343ddbf", "2f8b3c773c5d5649ec2ac53513d1cac8d0feb8583f902038afbd46f96d20feae"),
            new Edition("Far Spindle 40", "66f0b04b7305ab1d4d777cd2d321aa1d31f2796a75ae52ea4838854de773d448", "2f8b3c773c5d5649ec2ac53513d1cac8d0feb8583f902038afbd46f96d20feae"),
            new Edition("Far Spindle 41", "938dcd365261e7d9f797e651cf0520b3aabc415e482f0d9e348a3744142af0f0", "2f8b3c773c5d5649ec2ac53513d1cac8d0feb8583f902038afbd46f96d20feae"),
            new Edition("Far Spindle 42", "eb60cbcfe413ac8cb083b1be2145ffc77b57ecb9b816da6a83f44cc915cfe8d7", "2f8b3c773c5d5649ec2ac53513d1cac8d0feb8583f902038afbd46f96d20feae"),
            new Edition("Far Spindle 43", "d88fb1da2ac9437bab008bef612230409fd93af8e78baad2f1cdb9f33e3f2117", "dcde109fbc30a8a6d1bb7b09d30d87ae8922de8e1431e6e4913e673713500071"),
            new Edition("Far Spindle 44", "d0b33e5be422a49adcae1dd27c29447fa35d6aa8f5f6546e80f1afe0579aeb81", "8f0aabdda59e83aa835bbe99bb7b81a5154609da5b683e1ad312c75bf3f30ea1"),
            new Edition("Far Spindle 45", "9a688f39aeb42e7148becb964b1ca78c3c6ddb3b8ffe01ef0a08349a870c5a5a", "2ed2b96bc18b225ae40cdf0dd8b8cbf50e9ded2eaec392e253713ec7fb220b63"),
            new Edition("Far Spindle 46", "40c0970d9182ae05c4c004e9eb9b4f394d906f9c487327f2056f5cd204ae92c9", "4addaa8c0ceeac22bc29898052a159544a27ff1202a5dcbf847c10c287ef73b2"),
            new Edition("Far Spindle 47", "814c0b2aedf43e6496a0fefa8bfe91045afa77bda60c28190422e863e1888590", "0a6c230798113c318828dd7f59c69957dda687ade7924fb6c445be6d157d2aec"),
            new Edition("Far Spindle 48", "6553ee6f511adac268d6a68f017c69038f3a1f4c159e4a3cfc4046402ff54924", "46c591b23f784a6b2e1bea47cbb3d3e483c762dd9209071cb5ba61a2ffaa38cc"),
            new Edition("Far Spindle 49", "c868a21bd73a84dcd537b6bd0a0fb2e8f0a4fa6d029e5854256dbb7c04dbd0e1", "4e5bedeba7f6ec7df7eb07569e338d3047e01b328aa010ec807776089d232606"),
            new Edition("Far Spindle 50", "3d435d22184f96ea3fd038f679f35c256d18434c562f7d377c72dffe6ce6bb33", "5c42faa0c354576bde6e6c52687ac0c438e28866bc3a46d4e1d5926113985c3c"),
            new Edition("Far Spindle 51", "967ccee711e67a0ea7633637c506c52978a75b51d469f2e352a3de8fad26f74e", "5a9f3e7f138c432fe1d6fea619121510371732e601d4414cc26ea1be5066cbc0"),
            new Edition("Far Spindle 52", "1756bc667d21def12ea34549231f6ab278a3544ef24c1cb305543ee734680f35", "6ade93d68b1159d89a92c2c3ac34d1aafb0a59f608fc59ff180214e7e28e16be"),
            new Edition("Far Spindle 53", "62303e734f772d3e20d9de9d9b41b56a3ad4f6f2177936e91d52085302bbbe9c", "04b61d899cb827be889d5002e72097da429a667541113b61d5bdb18b8d171e87"),
            new Edition("Far Spindle 54", "a763412b76c052c2bfb3161a2c71a7fea1eb74b22bee0064dff3c793f8387946", "107956f2ad0c65b5b0c9494848d8d6b42351ecbb605e84be05d52ea5ebc50abb"),
            new Edition("Far Spindle 55", "fbacca4d3bd7e7155c37aab638c4d24c5e90af7dcb9333d61c18b551402d37f6", "c78280db98dfb106cd106682ab1cda5f2c2b75984be5f53764de6233f44db072"),
            new Edition("Far Spindle 56", "714824d295694d85c86ddc1f59bd574753cbfc34eb0534d7f09230fe6c88057d", "b2fa81372da78dfe851dc6efa1f48cfaeb27b22bf8ced7639cf2018e848b17d3"),
            new Edition("Far Spindle 57", "1f7c3e1e2cb7f2253d037f09792688e2bd8c8475801a379080ea734e0633b7b3", "3ea2948b0bfa8a1fdb6cb818e791262f43f6c96bcdf58a31bbd22dbe7c5cd808"),
            new Edition("Far Spindle 58", "b370bd421b228e6523717b958f677c855b16f3c56a5abfc495dfa2f2931f5983", "f56baec1cc7914a03e6e57af35f9e8372332b72db1843fe10f87005c7c1f1f06"),
            new Edition("Far Spindle 59", "7c1ce5f206122d537babd4b7d09e3e8f2240c59733ca5a6237bfe471da848ddb", "1b5aa8932816e45bc15ae586e7a7db063aa1ffb984b9e04b89f57cadd70da9e0"),
            new Edition("Far Spindle 60", "b414c507734b39eaea05b9d8cf093f4262062ef3af75e0c9c5e3de11c9342b54", "d492b02a72a2eae646db4d65a76372b2e505fc01fe8e8a7319746b1afb8715b9"),
        };

        internal static Edition Match(string story,string ui)
        {
            return All.FirstOrDefault(e=>e.Story==story && e.UI==ui);
        }

        internal static bool KnownFile(string key,string hash)
        {
            return All.Any(e=>(key==Package.Story && hash==e.Story) || (key==Package.UI && hash==e.UI));
        }

        static string Describe(string key,string hash)
        {
            string file=Path.GetFileName(key);
            if (hash=="-") return file+" — файла немає";
            var names=All.Where(e=>(key==Package.Story ? e.Story : e.UI)==hash).Select(e=>e.Name).ToArray();
            string message=names.Length==0 ? "невідома версія" :
                names.Length==1 ? names[0] : "збіг у кількох випусках";
            return file+" — "+message+" ("+hash.Substring(0,12)+")";
        }

        internal static string Explain(Package pkg,string story,string ui)
        {
            if ((story=="-" || story==pkg.Hashes[Package.Story]) &&
                (ui=="-" || ui==pkg.Hashes[Package.UI]))
                return story=="-" || ui=="-" ? "Додати відсутні тексти редакції 60." : "Тексти редакції 60 вже є.";
            Edition found=Match(story,ui);
            if (found!=null) return "Оновити тексти "+found.Name+" → редакція 60. Перед заміною буде створено копії.";
            bool mixed=KnownFile(Package.Story,story) && KnownFile(Package.UI,ui);
            throw new InvalidOperationException(
                (mixed ? "Файли з різних випусків. " : "Невідома редакція або власні правки. ")+
                "Змін не внесено.\r\n"+Describe(Package.Story,story)+"\r\n"+Describe(Package.UI,ui)+
                "\r\nЗбережіть обидва JSON окремо. Не видаляйте їх.");
        }
    }
}
