#include "pch.h"
#include "CppUnitTest.h"
#include "BonParser.h"
#include "BonWriter.h"
#include "BonCom.h"
#include <cstring>
#include <sstream>
#include <fstream>
#include <filesystem>

using namespace Microsoft::VisualStudio::CppUnitTestFramework;

namespace testNative
{
	TEST_CLASS(testNative)
	{
	public:
		TEST_METHOD(ComAbiRoundTrip)
		{
			using namespace Bwerenzahca::Text::Bon::Abi;
			IBonFactory* factory = nullptr;
			Assert::AreEqual(S_OK, BonCreateFactory(&factory));
			void* queried = nullptr;
			Assert::AreEqual(S_OK, factory->QueryInterface(IID_IBonFactory, &queried));
			static_cast<IBonFactory*>(queried)->Release();
			IBonValue* invalid = nullptr;
			constexpr char bad[] = "<a@I>{\"x\"}";
			Assert::AreEqual(HRESULT_FROM_WIN32(ERROR_INVALID_DATA),
				factory->Parse(bad, sizeof(bad) - 1, &invalid));
			Assert::IsNull(invalid);
			IBonValue* record = nullptr;
			constexpr char input[] = "<a@I,b@S,c@I>{1,\"x\",}";
			Assert::AreEqual(S_OK, factory->Parse(input, sizeof(input) - 1, &record));
			uint64_t count = 0;
			Assert::AreEqual(S_OK, record->GetCount(&count));
			Assert::AreEqual(uint64_t(3), count);
			IBonValue* empty = nullptr;
			Assert::AreEqual(S_FALSE, record->GetAt(2, &empty));
			Assert::IsNull(empty);
			IBonSchema* schema = nullptr;
			Assert::AreEqual(S_OK, record->GetSchema(&schema));
			char name[2]{};
			uint64_t length = 0;
			Assert::AreEqual(S_OK, schema->GetFieldName(1, name, sizeof(name), &length));
			Assert::AreEqual("b", name);
			IBonValue* number = nullptr;
			Assert::AreEqual(S_OK, record->GetAt(0, &number));
			int64_t integer = 0;
			Assert::AreEqual(S_OK, number->GetInt64(&integer));
			Assert::AreEqual(int64_t(1), integer);
			Assert::AreEqual(HRESULT_FROM_WIN32(ERROR_INSUFFICIENT_BUFFER), factory->Write(record, nullptr, 0, &length));
			std::string written(static_cast<size_t>(length), '\0');
			Assert::AreEqual(S_OK, factory->Write(record, written.data(), written.size(), &length));
			Assert::IsTrue(written == "<a@I,b@S,c@I>{1,\"x\"}");
			number->Release(); schema->Release(); record->Release(); factory->Release();
		}
		
		TEST_METHOD(ComAbiBuildAndWrite)
		{
			using namespace Bwerenzahca::Text::Bon::Abi;
			IBonFactory* factory = nullptr;
			Assert::AreEqual(S_OK, BonCreateFactory(&factory));
			IBonBuilder* builder = nullptr;
			IBonWriter* writer = nullptr;
			Assert::AreEqual(S_OK, factory->QueryInterface(IID_IBonBuilder, reinterpret_cast<void**>(&builder)));
			Assert::AreEqual(S_OK, factory->QueryInterface(IID_IBonWriter, reinterpret_cast<void**>(&writer)));
			// どのインターフェースから取得しても IUnknown は同じ
			IUnknown* identities[2]{};
			Assert::AreEqual(S_OK, factory->QueryInterface(IID_IUnknown, reinterpret_cast<void**>(&identities[0])));
			Assert::AreEqual(S_OK, writer->QueryInterface(IID_IUnknown, reinterpret_cast<void**>(&identities[1])));
			Assert::IsTrue(identities[0] == identities[1]);
			identities[0]->Release(); identities[1]->Release();
			factory->Release(); // 残りの参照だけで使える

			const auto field = [](std::string_view name, FieldKind kind, int32_t type = -1, IBonSchema* nested = nullptr) {
				return FieldDefinition{ name.data(), name.size(), static_cast<int32_t>(kind), type, nested };
			};
			constexpr int32_t I = static_cast<int32_t>(ValueType::Int);
			constexpr int32_t U = static_cast<int32_t>(ValueType::UInt);

			IBonSchema* inner = nullptr;
			const FieldDefinition innerFields[] = { field("x", FieldKind::Untyped), field("y", FieldKind::Untyped) };
			Assert::AreEqual(S_OK, builder->CreateSchema(innerFields, 2, &inner));
			IBonSchema* schema = nullptr;
			const FieldDefinition fields[] = {
				field("id", FieldKind::Scalar, I), field("u", FieldKind::Scalar, U), field("empty", FieldKind::Untyped),
				field("r", FieldKind::Record, -1, inner), field("rows", FieldKind::RecordArray, -1, inner),
				field("n", FieldKind::ScalarArray, I), field("last", FieldKind::Untyped) };
			Assert::AreEqual(S_OK, builder->CreateSchema(fields, 7, &schema));

			IBonValue *integer = nullptr, *max = nullptr, *text = nullptr, *flag = nullptr, *number = nullptr;
			Assert::AreEqual(S_OK, builder->CreateInt64(-1, &integer));
			Assert::AreEqual(S_OK, builder->CreateUInt64(UINT64_MAX, &max));
			Assert::AreEqual(S_OK, builder->CreateString("\xE3\x81\x82", 3, &text));
			Assert::AreEqual(S_OK, builder->CreateBool(2, &flag));
			Assert::AreEqual(S_OK, builder->CreateDouble(24, &number));
			IBonValue *innerRecord = nullptr, *rows = nullptr, *numbers = nullptr, *record = nullptr;
			IBonValue* const innerValues[] = { flag, number };
			Assert::AreEqual(S_OK, builder->CreateRecord(inner, innerValues, 2, &innerRecord));
			Assert::AreEqual(S_OK, builder->CreateRecordArray(inner, &innerRecord, 1, &rows));
			IBonValue* const elements[] = { integer, nullptr, integer };
			Assert::AreEqual(S_OK, builder->CreateScalarArray(I, elements, 3, &numbers));
			IBonValue* const values[] = { integer, max, nullptr, innerRecord, rows, numbers };
			Assert::AreEqual(S_OK, builder->CreateRecord(schema, values, 6, &record));

			const auto write = [&](IBonValue* value, const WriterOptions* options) {
				uint64_t length = 0;
				Assert::AreEqual(HRESULT_FROM_WIN32(ERROR_INSUFFICIENT_BUFFER), writer->Write(value, options, nullptr, 0, &length));
				std::string result(static_cast<size_t>(length), '\0');
				Assert::AreEqual(S_OK, writer->Write(value, options, result.data(), result.size(), &length));
				return result;
			};
			const auto compact = write(record, nullptr);
			Assert::AreEqual(std::string("<id@I,u@U,empty,r<x,y>,rows[x,y],n[@I],last>"
				"{-1,18446744073709551615,,{t,24.0},[{t,24.0}],[{-1}{}{-1}]}"), compact);

			// 整形設定は C++ API と同じ結果になる
			Bwerenzahca::Text::Bon::BonWriterOptions nativeOptions;
			nativeOptions.indented = true;
			nativeOptions.indentText = "  ";
			nativeOptions.newLine = "\r\n";
			const WriterOptions options{ 1, 1, "  ", 2 };
			const auto expected = Bwerenzahca::Text::Bon::BonWriter::Write(
				*Bwerenzahca::Text::Bon::BonParser::Parse(compact), nativeOptions);
			Assert::AreEqual(expected, write(record, &options));

			// UTF-8 のパスに書き、不正な値では既存のファイルに触れない
			const auto path = std::filesystem::temp_directory_path() / L"bon-com-\u3042.bon";
			const auto utf8Path = path.u8string();
			const auto* pathText = reinterpret_cast<const char*>(utf8Path.c_str());
			Assert::AreEqual(S_OK, writer->WriteFile(record, &options, pathText, utf8Path.size()));
			Assert::AreEqual(E_INVALIDARG, writer->WriteFile(integer, nullptr, pathText, utf8Path.size()));
			std::ifstream file(path, std::ios::binary);
			std::string written((std::istreambuf_iterator<char>(file)), std::istreambuf_iterator<char>());
			file.close();
			std::filesystem::remove(path);
			Assert::AreEqual(expected, written);
			const auto missing = (std::filesystem::temp_directory_path() / "no-such-dir-bon" / "x.bon").u8string();
			Assert::AreEqual(HRESULT_FROM_WIN32(ERROR_PATH_NOT_FOUND),
				writer->WriteFile(record, nullptr, reinterpret_cast<const char*>(missing.c_str()), missing.size()));
			Assert::AreEqual(E_INVALIDARG, writer->WriteFile(record, nullptr, "\xFF", 1));

			// 不正な入力では出力が nullptr になる
			IBonValue* bad = integer;
			Assert::AreEqual(E_INVALIDARG, builder->CreateRecord(schema, &text, 1, &bad));
			Assert::IsNull(bad);
			Assert::AreEqual(E_INVALIDARG, builder->CreateRecordArray(inner, &record, 1, &bad));
			Assert::AreEqual(E_INVALIDARG, builder->CreateRecordArray(inner, &integer, 1, &bad));
			Assert::AreEqual(E_INVALIDARG, builder->CreateRecordArray(inner, elements + 1, 1, &bad));
			Assert::AreEqual(E_INVALIDARG, builder->CreateScalarArray(I, &text, 1, &bad));
			Assert::AreEqual(E_INVALIDARG, builder->CreateScalarArray(-1, &record, 1, &bad));
			Assert::AreEqual(E_INVALIDARG, builder->CreateScalarArray(5, nullptr, 0, &bad));
			Assert::AreEqual(E_POINTER, builder->CreateRecord(schema, nullptr, 1, &bad));
			Assert::AreEqual(E_POINTER, builder->CreateString(nullptr, 1, &bad));
			Assert::AreEqual(E_POINTER, builder->CreateInt64(1, nullptr));
			IBonSchema* badSchema = nullptr;
			Assert::AreEqual(E_INVALIDARG, builder->CreateSchema(nullptr, 0, &badSchema));
			for (const auto& definition : { field("a b", FieldKind::Untyped), field("a", FieldKind::Untyped, I),
				field("a", FieldKind::Scalar), field("a", FieldKind::Scalar, 5), field("a", FieldKind::Record),
				field("a", FieldKind::Untyped, -1, inner), field("a", static_cast<FieldKind>(9)) }) {
				Assert::AreEqual(E_INVALIDARG, builder->CreateSchema(&definition, 1, &badSchema));
				Assert::IsNull(badSchema);
			}
			uint64_t length = 0;
			const WriterOptions badIndent{ 1, 0, "x", 1 };
			Assert::AreEqual(E_INVALIDARG, writer->Write(record, &badIndent, nullptr, 0, &length));
			IBonValue *nan = nullptr, *nanRecord = nullptr;
			Assert::AreEqual(S_OK, builder->CreateDouble(std::numeric_limits<double>::quiet_NaN(), &nan));
			Assert::AreEqual(S_OK, builder->CreateRecord(inner, &nan, 1, &nanRecord));
			Assert::AreEqual(E_INVALIDARG, writer->Write(nanRecord, nullptr, nullptr, 0, &length));

			// 子を解放しても親の値は残る
			for (IUnknown* item : std::initializer_list<IUnknown*>{ nan, nanRecord, integer, max, text, flag, number,
				innerRecord, rows, numbers, inner, schema }) item->Release();
			Assert::AreEqual(compact, write(record, nullptr));
			record->Release(); builder->Release();
			Assert::AreEqual(ULONG(0), writer->Release());
		}

		TEST_METHOD(TestMethod1)
		{
			using namespace Bwerenzahca::Text::Bon;
			auto value = BonParser::Parse("<a@I,b@S,c[@I]>{1,\"x\",[{} {2}]}");
			auto record = std::dynamic_pointer_cast<IBonRecord>(value);
			Assert::IsNotNull(record.get());
			Assert::AreEqual(std::int64_t(1), std::dynamic_pointer_cast<IBonLong>(record->At("a"))->Value());
			auto array = std::dynamic_pointer_cast<IBonScalarArray>(record->At("c"));
			Assert::AreEqual(std::size_t(2), array->Count());
			Assert::IsNull(array->At(0).get());
			Assert::AreEqual(std::int64_t(2), std::dynamic_pointer_cast<IBonLong>(array->At(1))->Value());
		}

		TEST_METHOD(InvalidInput)
		{
			using namespace Bwerenzahca::Text::Bon;
			for (const auto& item : { std::pair{"<a@I>{\"x\"}", "BON022"},
				std::pair{"<a>{-0}", "BON011"}, std::pair{"<a>[{1}{2.}]", "BON023"},
				std::pair{"<a,b>{1,2,3}", "BON024"},
				std::pair{"<a[] @I>{}", "BON018"}, std::pair{"<a[@I] @I>{}", "BON018"},
				std::pair{"<a[x] @I>{}", "BON018"} }) {
				try { BonParser::Parse(item.first); Assert::Fail(); }
				catch (const BonFormatException& e) { Assert::AreEqual(item.second, e.code.c_str()); }
			}
		}

		TEST_METHOD(UnsignedInteger)
		{
			using namespace Bwerenzahca::Text::Bon;
			auto ULong = [](const BonValuePtr& value) {
				auto u = std::dynamic_pointer_cast<IBonULong>(value);
				Assert::IsNotNull(u.get());
				return u->Value();
			};
			auto Long = [](const BonValuePtr& value) {
				auto l = std::dynamic_pointer_cast<IBonLong>(value);
				Assert::IsNotNull(l.get());
				return l->Value();
			};

			// 読み取り（仕様 4.1、4.3）
			for (const auto& [literal, expected] : { std::pair{"0", 0ull}, std::pair{"007", 7ull},
				std::pair{"9223372036854775808", 9223372036854775808ull}, std::pair{"18446744073709551615", 18446744073709551615ull} }) {
				auto record = std::dynamic_pointer_cast<IBonRecord>(BonParser::Parse(std::string("<a@U>{") + literal + "}"));
				Assert::AreEqual(static_cast<std::uint64_t>(expected), ULong(record->At(0)));
			}
			auto value = std::dynamic_pointer_cast<IBonRecord>(BonParser::Parse(
				"<a@U, b[@U], c[], d, e>{1, [{2} {} {18446744073709551615}], [@U {3}], [@U {4}], 5}"));
			Assert::AreEqual(std::uint64_t(1), ULong(value->At("a")));
			auto b = std::dynamic_pointer_cast<IBonScalarArray>(value->At("b"));
			Assert::IsTrue(b->ElementType() == BonScalarType::UInt);
			Assert::AreEqual(std::uint64_t(2), ULong(b->At(0)));
			Assert::IsNull(b->At(1).get());
			Assert::AreEqual((std::numeric_limits<std::uint64_t>::max)(), ULong(b->At(2)));
			Assert::AreEqual(std::uint64_t(3), ULong(std::dynamic_pointer_cast<IBonScalarArray>(value->At("c"))->At(0)));
			Assert::IsTrue(std::dynamic_pointer_cast<IBonScalarArray>(value->At("d"))->InferredType() == BonScalarType::UInt);
			Assert::AreEqual(std::int64_t(5), Long(value->At("e")));
			auto rows = std::dynamic_pointer_cast<IBonRecordArray>(BonParser::Parse("<a@U, b>[{1, 1} {2, 2}]"));
			Assert::AreEqual(std::uint64_t(2), ULong(rows->At(1)->At(0)));
			Assert::AreEqual(std::int64_t(2), Long(rows->At(1)->At(1)));

			// 不正入力（C# の ParserTest と同じ入力とコード）
			for (const auto& item : { std::pair{"<a@u>{1}", "BON007"}, std::pair{"<a[@UI]>{}", "BON007"},
				std::pair{"<a>{18446744073709551615}", "BON009"}, std::pair{"<a@I>{18446744073709551615}", "BON009"},
				std::pair{"<a@U>{18446744073709551616}", "BON009"}, std::pair{"<a@U>{-1}", "BON009"},
				std::pair{"<a[@U]>{[{-1}]}", "BON009"}, std::pair{"<a>{[@U {18446744073709551616}]}", "BON009"},
				std::pair{"<a@U>{+1}", "BON008"}, std::pair{"<a@U>{-0}", "BON011"},
				std::pair{"<x[@U]>{ [@U {1}] }", "BON020"},
				std::pair{"<a@U>{1.0}", "BON022"}, std::pair{"<a@U>{\"1\"}", "BON022"}, std::pair{"<a@U>{t}", "BON022"},
				std::pair{"<a[@U]>{[{1.}]}", "BON022"}, std::pair{"<a@U>{[@U {1}]}", "BON022"} }) {
				try { BonParser::Parse(item.first); Assert::Fail(); }
				catch (const BonFormatException& e) { Assert::AreEqual(item.second, e.code.c_str()); }
			}

			// 値の変換（C# の ValueTest と同じ振る舞い）
			auto max = MakeBonULong((std::numeric_limits<std::uint64_t>::max)());
			Assert::IsTrue(max->GetBonType() == BonType::UInt);
			Assert::AreEqual(std::string("18446744073709551615"), max->ToStr());
			Assert::AreEqual(18446744073709551615.0, max->ToDouble());
			Assert::IsTrue(max->ToBool());
			Assert::ExpectException<std::out_of_range>([&] { max->ToLong(); });
			Assert::ExpectException<std::out_of_range>([&] { max->ToInt(); });
			Assert::ExpectException<std::out_of_range>([] { MakeBonULong(2147483648ull)->ToInt(); });
			Assert::AreEqual((std::numeric_limits<std::int64_t>::max)(), MakeBonULong(9223372036854775807ull)->ToLong());
			Assert::AreEqual(std::uint64_t(5), MakeBonInt(5)->ToULong());
			Assert::ExpectException<std::out_of_range>([] { MakeBonInt(-1)->ToULong(); });
			Assert::ExpectException<std::out_of_range>([] { MakeBonLong(-1)->ToULong(); });
			Assert::AreEqual(std::uint64_t(1), MakeBonBool(true)->ToULong());
			Assert::AreEqual(std::uint64_t(2), MakeBonDouble(2.9)->ToULong());
			Assert::AreEqual(std::uint64_t(0), MakeBonDouble(-0.5)->ToULong());
			Assert::ExpectException<std::out_of_range>([] { MakeBonDouble(-1.0)->ToULong(); });
			Assert::ExpectException<std::out_of_range>([] { MakeBonDouble(18446744073709551616.0)->ToULong(); });
			Assert::ExpectException<std::out_of_range>([] { MakeBonDouble(std::numeric_limits<double>::quiet_NaN())->ToULong(); });
			Assert::AreEqual((std::numeric_limits<std::uint64_t>::max)(), MakeBonString("18446744073709551615")->ToULong());
			Assert::ExpectException<std::out_of_range>([] { MakeBonString("18446744073709551616")->ToULong(); });
			Assert::ExpectException<std::out_of_range>([] { MakeBonString("-1")->ToULong(); });
			Assert::ExpectException<std::out_of_range>([] { MakeBonString("-0")->ToULong(); });
			Assert::ExpectException<std::invalid_argument>([] { MakeBonString("+1")->ToULong(); });
			Assert::ExpectException<std::invalid_argument>([] { MakeBonString("1.0")->ToULong(); });
			Assert::ExpectException<std::invalid_argument>([] { MakeBonString("-x")->ToULong(); });

			// コンテナ（型注釈 U のない位置には符号なし整数を置けない）
			auto schema = MakeBonSchema({ BonField::Scalar("u", BonScalarType::UInt), BonField::Untyped("v"),
				BonField::ScalarArray("w"), BonField::ScalarArray("x", BonScalarType::UInt) });
			auto unsignedArray = MakeBonScalarArray(BonScalarType::UInt, { MakeBonULong(1), nullptr });
			Assert::IsTrue(unsignedArray->InferredType() == BonScalarType::UInt);
			Assert::AreEqual(std::size_t(4), MakeBonRecord(schema, { MakeBonULong(1), MakeBonLong(2), unsignedArray, unsignedArray })->Count());
			MakeBonRecord(schema, { nullptr, unsignedArray });
			Assert::ExpectException<std::invalid_argument>([&] { MakeBonRecord(schema, { MakeBonLong(1) }); });
			Assert::ExpectException<std::invalid_argument>([&] { MakeBonRecord(schema, { nullptr, MakeBonULong(1) }); });
			Assert::ExpectException<std::invalid_argument>([] { MakeBonScalarArray(std::nullopt, { MakeBonULong(1) }); });
			Assert::ExpectException<std::invalid_argument>([] { MakeBonScalarArray(BonScalarType::Int, { MakeBonULong(1) }); });
			Assert::ExpectException<std::invalid_argument>([] { MakeBonScalarArray(BonScalarType::UInt, { MakeBonLong(1) }); });
			Assert::ExpectException<std::invalid_argument>([&] {
				MakeBonRecord(schema, { nullptr, nullptr, nullptr, MakeBonScalarArray(BonScalarType::Int, { MakeBonLong(1) }) }); });
		}

		TEST_METHOD(Examples)
		{
			using namespace Bwerenzahca::Text::Bon;
			auto root = std::filesystem::path(__FILE__).parent_path().parent_path().parent_path();
			for (auto name : { "001.bon", "002.bon" }) {
				auto orders = std::dynamic_pointer_cast<IBonRecordArray>(BonParser::ParseFile((root / "examples" / "data" / name).string()));
				Assert::IsNotNull(orders.get());
				Assert::AreEqual(std::size_t(2), orders->Count());
				Assert::AreEqual(std::int64_t(100145), std::dynamic_pointer_cast<IBonLong>(orders->At(0)->At("orderId"))->Value());
			}
			auto record = std::dynamic_pointer_cast<IBonRecord>(BonParser::ParseFile((root / "examples" / "data" / "003.bon").string()));
			Assert::IsNotNull(record.get());
			auto numbers = std::dynamic_pointer_cast<IBonScalarArray>(record->At("a"));
			Assert::AreEqual(std::size_t(9), numbers->Count());
			Assert::AreEqual(std::int64_t(23), std::dynamic_pointer_cast<IBonLong>(numbers->At(numbers->Count() - 1))->Value());
		}

		TEST_METHOD(Factories)
		{
			using namespace Bwerenzahca::Text::Bon;
			auto inner = MakeBonSchema({ BonField::Scalar("x", BonScalarType::Int) });
			auto schema = MakeBonSchema({
				BonField::Scalar("a", BonScalarType::Int),
				BonField::Untyped("b"),
				BonField::Record("c", inner),
				BonField::ScalarArray("d", BonScalarType::String),
				BonField::Untyped("e") });

			// 入れ子スキーマは内容で比べるので、別に作った同じ内容のスキーマも受け付ける
			auto sameInner = std::make_shared<const BonSchema>(*inner);
			auto record = MakeBonRecord(schema, {
				MakeBonInt(5),
				MakeBonString("s"),
				MakeBonRecord(sameInner, { MakeBonLong(7) }),
				MakeBonScalarArray(std::nullopt, { MakeBonString("p"), nullptr }) });
			Assert::IsTrue(record->GetBonType() == BonType::Record);
			Assert::AreEqual(std::size_t(5), record->Count());
			Assert::IsNull(record->At("e").get());
			Assert::AreEqual(5, std::dynamic_pointer_cast<IBonInt>(record->At(0))->Value());
			Assert::AreEqual(std::string("s"), std::dynamic_pointer_cast<IBonString>(record->At("b"))->Value());
			auto scalars = std::dynamic_pointer_cast<IBonScalarArray>(record->At("d"));
			Assert::IsFalse(scalars->ElementType().has_value());
			Assert::IsTrue(scalars->InferredType() == BonScalarType::String);
			Assert::ExpectException<std::out_of_range>([&] { record->At("zz"); });
			Assert::ExpectException<std::out_of_range>([&] { record->At(std::size_t(5)); });

			auto rows = MakeBonRecordArray(schema, { record, MakeBonRecord(schema, {}) });
			Assert::AreEqual(std::size_t(2), rows->Count());
			Assert::IsNull(rows->At(1)->At("a").get());

			// 不正な値
			Assert::ExpectException<std::invalid_argument>([&] { MakeBonRecord(nullptr, {}); });
			Assert::ExpectException<std::invalid_argument>([&] { MakeBonRecord(inner, { MakeBonLong(1), MakeBonLong(2) }); });
			Assert::ExpectException<std::invalid_argument>([&] { MakeBonRecord(inner, { MakeBonString("1") }); });
			Assert::ExpectException<std::invalid_argument>([&] { MakeBonRecord(schema, { nullptr, nullptr, MakeBonRecord(schema, {}) }); });
			Assert::ExpectException<std::invalid_argument>([&] { MakeBonRecord(schema, { nullptr, nullptr, nullptr, MakeBonScalarArray(BonScalarType::Int, {}) }); });
			Assert::ExpectException<std::invalid_argument>([&] { MakeBonRecordArray(schema, { record, nullptr }); });
			Assert::ExpectException<std::invalid_argument>([&] { MakeBonRecordArray(schema, { MakeBonRecord(inner, {}) }); });
			Assert::ExpectException<std::invalid_argument>([&] {
				MakeBonRecordArray(schema, { MakeBonRecord(schema, { nullptr, MakeBonLong(1) }), MakeBonRecord(schema, { nullptr, MakeBonString("1") }) }); });
			Assert::ExpectException<std::invalid_argument>([&] { MakeBonScalarArray(static_cast<BonScalarType>(99), {}); });
			Assert::ExpectException<std::invalid_argument>([&] { MakeBonScalarArray(BonScalarType::Int, { MakeBonDouble(1.0) }); });
			Assert::ExpectException<std::invalid_argument>([&] { MakeBonScalarArray(std::nullopt, { MakeBonBool(true), MakeBonLong(1) }); });
		}

		TEST_METHOD(Schema)
		{
			using namespace Bwerenzahca::Text::Bon;
			// 型コード
			for (auto type : { BonScalarType::Bool, BonScalarType::Int, BonScalarType::UInt, BonScalarType::Float, BonScalarType::String }) {
				Assert::IsTrue(ParseTypeCode(ToTypeCode(type)) == type);
			}
			Assert::AreEqual('I', ToTypeCode(BonScalarType::Int));
			Assert::IsFalse(ParseTypeCode('i').has_value());
			Assert::AreEqual('U', ToTypeCode(BonScalarType::UInt));
			Assert::IsFalse(ParseTypeCode('u').has_value());
			Assert::ExpectException<std::invalid_argument>([] { ToTypeCode(static_cast<BonScalarType>(99)); });

			// フィールド名（仕様 3.5）
			for (auto name : { "a", "123", "-a", "_A-z9", "\xE5\x90\x8D\xE5\x89\x8D", "\xC4\x80", "\xF0\x9F\x98\x80" }) {
				Assert::IsTrue(BonField::IsValidName(name), L"valid name");
			}
			for (auto name : { "", "a b", "a@", "a,b", "\xC3\xA9", "\xC2\x80", "\xE3\x80", "\xC0\x80", "\xED\xA0\x80", "\x80" }) {
				Assert::IsFalse(BonField::IsValidName(name), L"invalid name");
			}
			Assert::ExpectException<std::invalid_argument>([] { BonField::Untyped("a b"); });
			Assert::ExpectException<std::invalid_argument>([] { BonField::Record("a", nullptr); });
			Assert::ExpectException<std::invalid_argument>([] { BonField::RecordArray("a", nullptr); });
			Assert::ExpectException<std::invalid_argument>([] { BonField::Scalar("a", static_cast<BonScalarType>(99)); });
			Assert::ExpectException<std::invalid_argument>([] { BonField::ScalarArray("a", static_cast<BonScalarType>(99)); });

			// フィールドの種類ごとの属性
			auto inner = MakeBonSchema({ BonField::Untyped("x"), BonField::Untyped("y") });
			auto record = BonField::Record("c", inner);
			Assert::IsTrue(record.Kind() == BonFieldKind::Record);
			Assert::IsFalse(record.Type().has_value());
			Assert::IsTrue(record.Schema() == inner);
			auto scalars = BonField::ScalarArray("b");
			Assert::IsTrue(scalars.Kind() == BonFieldKind::ScalarArray);
			Assert::IsFalse(scalars.Type().has_value());
			Assert::IsNull(scalars.Schema().get());

			// スキーマの制約
			Assert::ExpectException<std::invalid_argument>([] { BonSchema({}); });
			Assert::ExpectException<std::invalid_argument>([] { BonSchema({ BonField::Untyped("a"), BonField::Scalar("a", BonScalarType::Int) }); });

			// 検索
			BonSchema schema({
				BonField::Scalar("a", BonScalarType::Int),
				BonField::ScalarArray("b", BonScalarType::String),
				record,
				BonField::RecordArray("d", MakeBonSchema({ BonField::Untyped("e"), BonField::Scalar("f", BonScalarType::Bool) })),
				BonField::ScalarArray("g") });
			Assert::AreEqual(std::size_t(5), schema.Count());
			Assert::AreEqual(std::size_t(2), schema.IndexOf("c"));
			Assert::AreEqual(BonSchema::npos, schema.IndexOf("z"));
			Assert::IsTrue(schema.Contains("d"));
			Assert::IsFalse(schema.Contains("z"));
			Assert::IsNull(schema.TryGetField("z"));
			Assert::AreEqual(std::string("b"), schema.TryGetField("b")->Name());
			Assert::AreEqual(std::string("a"), schema.At(0).Name());
			Assert::IsTrue(schema.At("a").Type() == BonScalarType::Int);
			Assert::ExpectException<std::out_of_range>([&] { schema.At("z"); });
			Assert::ExpectException<std::out_of_range>([&] { schema.At(std::size_t(5)); });
			std::size_t count = 0;
			for (const auto& field : schema) { (void)field; ++count; }
			Assert::AreEqual(std::size_t(5), count);

			// 表記と往復
			const std::string text = "<a@I, b[@S], c<x, y>, d[e, f@B], g[]>";
			Assert::AreEqual(text, schema.ToString());
			Assert::AreEqual(std::string("d[e, f@B]"), schema.At("d").ToString());
			auto parsed = std::dynamic_pointer_cast<IBonRecord>(BonParser::Parse("<a@I,b[ @S ],c<x,y>,d[e,f@B],g[]>{}"));
			Assert::AreEqual(text, parsed->Schema()->ToString());
			auto reparsed = std::dynamic_pointer_cast<IBonRecord>(BonParser::Parse(parsed->Schema()->ToString() + "{}"));
			Assert::IsTrue(*reparsed->Schema() == schema);

			// 等価性とハッシュ（入れ子スキーマは内容で比べる）
			BonSchema same({
				BonField::Scalar("a", BonScalarType::Int),
				BonField::ScalarArray("b", BonScalarType::String),
				BonField::Record("c", MakeBonSchema({ BonField::Untyped("x"), BonField::Untyped("y") })),
				BonField::RecordArray("d", MakeBonSchema({ BonField::Untyped("e"), BonField::Scalar("f", BonScalarType::Bool) })),
				BonField::ScalarArray("g") });
			Assert::IsTrue(schema == same);
			Assert::AreEqual(std::hash<BonSchema>{}(schema), std::hash<BonSchema>{}(same));
			Assert::IsTrue(BonField::Record("c", inner) != BonField::RecordArray("c", inner));
			Assert::IsTrue(BonField::ScalarArray("g") != BonField::ScalarArray("g", BonScalarType::Int));
			Assert::IsTrue(BonSchema({ BonField::Untyped("a"), BonField::Untyped("b") }) != BonSchema({ BonField::Untyped("b"), BonField::Untyped("a") }));
		}
	};
	// 書き出し（BonWriter）。期待するテキストは C# のテスト（WriterTest.cs）と共通
	namespace
	{
		using namespace Bwerenzahca::Text::Bon;

		std::string U8(const char8_t* text) { return reinterpret_cast<const char*>(text); }

		std::filesystem::path ExamplePath(const char* name)
		{
			return std::filesystem::path(__FILE__).parent_path().parent_path().parent_path() / "examples" / "data" / name;
		}

		BonWriterOptions IndentedOptions()
		{
			BonWriterOptions options;
			options.indented = true;
			return options;
		}

		/// 書き出して読み直し、もう一度書き出すと同じテキストになることを確かめる
		std::string AssertRoundTrip(const IBonValue& value, const BonWriterOptions& options = {})
		{
			auto text = BonWriter::Write(value, options);
			auto reparsed = BonParser::Parse(text);
			Assert::AreEqual(text, BonWriter::Write(*reparsed, options));
			return text;
		}

		std::shared_ptr<IBonRecord> MixedSample()
		{
			auto child = MakeBonSchema({ BonField::Untyped("x"), BonField::Untyped("y") });
			auto row = MakeBonSchema({ BonField::Untyped("k"), BonField::Untyped("v") });
			auto schema = MakeBonSchema({
				BonField::Scalar("id", BonScalarType::Int),
				BonField::Untyped("name"),
				BonField::ScalarArray("tags", BonScalarType::String),
				BonField::Scalar("score", BonScalarType::Float),
				BonField::Scalar("ok", BonScalarType::Bool),
				BonField::Record("child", child),
				BonField::RecordArray("rows", row),
				BonField::Untyped("any"),
				BonField::ScalarArray("list"),
				BonField::Untyped("tail") });
			return MakeBonRecord(schema, {
				MakeBonLong(1),
				MakeBonString("say \"hi\" #{x}#"),
				MakeBonScalarArray(std::nullopt, { MakeBonString("a"), nullptr }),
				MakeBonDouble(-0.0),
				MakeBonBool(true),
				MakeBonRecord(child, { nullptr, MakeBonLong(2) }),
				MakeBonRecordArray(row, { MakeBonRecord(row, { MakeBonLong(1), MakeBonString("x") }), MakeBonRecord(row, {}) }),
				nullptr,
				MakeBonScalarArray(BonScalarType::Float, { MakeBonDouble(0.5), MakeBonDouble(1e20) }),
				nullptr });
		}

		/// 定義と一致しない値を返す、利用者が実装したレコード
		class InconsistentRecord final : public IBonRecord
		{
		public:
			InconsistentRecord(std::shared_ptr<const BonSchema> schema, std::vector<BonValuePtr> values)
				: schema_(std::move(schema)), values_(std::move(values)) {}
			BonType GetBonType() const noexcept override { return BonType::Record; }
			const std::shared_ptr<const BonSchema>& Schema() const noexcept override { return schema_; }
			std::size_t Count() const noexcept override { return values_.size(); }
			const BonValuePtr& At(std::size_t index) const override { return values_.at(index); }
			const BonValuePtr& At(const std::string& name) const override { return values_.at(schema_->IndexOf(name)); }
		private:
			std::shared_ptr<const BonSchema> schema_;
			std::vector<BonValuePtr> values_;
		};

		/// 型注釈がなく、要素の型を検査しない、利用者が実装したスカラー配列
		class InconsistentScalarArray final : public IBonScalarArray
		{
		public:
			explicit InconsistentScalarArray(std::vector<std::shared_ptr<IBonScalarValue>> values) : values_(std::move(values)) {}
			BonType GetBonType() const noexcept override { return BonType::ScalarArray; }
			std::optional<BonScalarType> ElementType() const noexcept override { return std::nullopt; }
			std::optional<BonScalarType> InferredType() const noexcept override { return std::nullopt; }
			std::size_t Count() const noexcept override { return values_.size(); }
			const std::shared_ptr<IBonScalarValue>& At(std::size_t index) const override { return values_.at(index); }
		private:
			std::vector<std::shared_ptr<IBonScalarValue>> values_;
		};
	}

	TEST_CLASS(Writer)
	{
	public:

		TEST_METHOD(ExamplesRoundTrip)
		{
			BonWriterOptions crlf;
			crlf.indented = true;
			crlf.indentText = "  ";
			crlf.newLine = "\r\n";
			for (auto name : { "001.bon", "002.bon", "003.bon" }) {
				auto value = BonParser::ParseFile(ExamplePath(name).string());
				for (const auto& options : { BonWriterOptions{}, IndentedOptions(), crlf }) {
					AssertRoundTrip(*value, options);
				}
			}
		}

		TEST_METHOD(Example002Indented)
		{
			const auto expected = U8(
				u8"<orderId@I, orderDate@S, customer<id@I, name@S, tel@S, zip@S, addr@S>, details[seq@I, itemCode@S, quantity@I, price@I]>[\n"
				u8"\t{100145, \"2026-12-02\", {3246, \"Alice Johnson\", \"110-1234-1234\", \"001-0001\", \"札幌市北区北６条西１丁目１－１\"}, [\n"
				u8"\t\t{1, \"A038929\", 1, 1980}\n"
				u8"\t\t{2, \"A003148\", 2, 598}\n"
				u8"\t\t{3, \"B320330\", 1, 3980}\n"
				u8"\t]}\n"
				u8"\t{100146, \"2026-12-02\", {3247, \"Bob Smith\", \"119-0000-1111\", \"001-0002\", \"札幌市北区北６条西２丁目３－４\"}, [\n"
				u8"\t\t{1, \"A083221\", 1, 4980}\n"
				u8"\t\t{2, \"A770735\", 1, 1200}\n"
				u8"\t\t{3, \"B000529\", 10, 980}\n"
				u8"\t\t{4, \"A526991\", 2, 3980}\n"
				u8"\t]}\n"
				u8"]\n");
			Assert::AreEqual(expected, BonWriter::Write(*BonParser::ParseFile(ExamplePath("002.bon").string()), IndentedOptions()));
		}

		TEST_METHOD(Example001And003)
		{
			auto orders = BonWriter::Write(*BonParser::ParseFile(ExamplePath("001.bon").string()));
			Assert::AreEqual(std::size_t(0), orders.find("<orderId,orderDate,customer,details>[{100145,\"2026-12-02\",<id,name,tel,zip,addr>{3246,\"Bob Smith\","));
			Assert::AreNotEqual(std::string::npos, orders.find("<seq,itemCode,quantity,price>[{1,\"A038929\",1,1980}{2,\"A003148\",2,598}"));

			auto value = BonParser::ParseFile(ExamplePath("003.bon").string());
			Assert::AreEqual(std::string("<a[@I],b[],c,d,null,emptyIsOk[foo@S,bar@S]>{[{2}{3}{5}{7}{11}{13}{17}{19}{23}],[@S{\"fooooo\"}{\"baaaaa\"}],[@I{1}{1}{1}{1}],[{-1.0}{-2.0}],[{}{}{}],[]}"),
				BonWriter::Write(*value));
			Assert::AreEqual(std::string("<a[@I], b[], c, d, null, emptyIsOk[foo@S, bar@S]>{[{2} {3} {5} {7} {11} {13} {17} {19} {23}], [@S {\"fooooo\"} {\"baaaaa\"}], [@I {1} {1} {1} {1}], [{-1.0} {-2.0}], [{} {} {}], []}\n"),
				BonWriter::Write(*value, IndentedOptions()));
		}

		TEST_METHOD(MixedSampleMatchesManagedOutput)
		{
			auto value = MixedSample();
			Assert::AreEqual(std::string(
				"<id@I,name,tags[@S],score@F,ok@B,child<x,y>,rows[k,v],any,list[],tail>"
				"{1,\"say \"\"hi\"\" #{x}#\",[{\"a\"}{}],-0.0,t,{,2},[{1,\"x\"}{}],,[@F{0.5}{100000000000000000000.0}]}"),
				AssertRoundTrip(*value));
			Assert::AreEqual(std::string(
				"<id@I, name, tags[@S], score@F, ok@B, child<x, y>, rows[k, v], any, list[], tail>"
				"{1, \"say \"\"hi\"\" #{x}#\", [{\"a\"} {}], -0.0, t, {, 2}, [\n"
				"\t{1, \"x\"}\n"
				"\t{}\n"
				"], , [@F {0.5} {100000000000000000000.0}]}\n"),
				AssertRoundTrip(*value, IndentedOptions()));
			auto reparsed = std::dynamic_pointer_cast<IBonRecord>(BonParser::Parse(BonWriter::Write(*value)));
			Assert::IsTrue(std::signbit(std::dynamic_pointer_cast<IBonDouble>(reparsed->At("score"))->Value()));
			Assert::IsNull(reparsed->At("any").get());
			Assert::IsNull(reparsed->At("tail").get());
		}

		TEST_METHOD(Nulls)
		{
			auto schema = MakeBonSchema({ BonField::Untyped("a"), BonField::Untyped("b"), BonField::Untyped("c") });
			const std::pair<std::vector<BonValuePtr>, const char*> cases[] = {
				{ { MakeBonLong(1), MakeBonLong(2), MakeBonLong(3) }, "{1,2,3}" },
				{ { MakeBonLong(1), nullptr, MakeBonLong(3) }, "{1,,3}" },
				{ { nullptr, MakeBonLong(2), MakeBonLong(3) }, "{,2,3}" },
				{ { MakeBonLong(1), MakeBonLong(2), nullptr }, "{1,2}" },
				{ { MakeBonLong(1), nullptr, nullptr }, "{1}" },
				{ { MakeBonLong(1), MakeBonString("") }, "{1,\"\"}" },
				{ { nullptr, nullptr, MakeBonScalarArray(std::nullopt, {}) }, "{,,[]}" },
				{ {}, "{}" },
			};
			for (const auto& [values, text] : cases) {
				auto record = MakeBonRecord(schema, values);
				Assert::AreEqual(std::string("<a,b,c>") + text, AssertRoundTrip(*record));
			}

			auto row = MakeBonSchema({ BonField::Untyped("v") });
			auto outer = MakeBonSchema({ BonField::Untyped("rows"), BonField::Untyped("scalars"), BonField::ScalarArray("typed", BonScalarType::Int) });
			auto record = MakeBonRecord(outer, {
				MakeBonRecordArray(row, {}),
				MakeBonScalarArray(std::nullopt, { nullptr, nullptr }),
				MakeBonScalarArray(BonScalarType::Int, { nullptr, MakeBonLong(-5), nullptr }) });
			Assert::AreEqual(std::string("<rows,scalars,typed[@I]>{<v>[],[{}{}],[{}{-5}{}]}"), AssertRoundTrip(*record));
			Assert::AreEqual(std::string("<v>[]\n"), AssertRoundTrip(*MakeBonRecordArray(row, {}), IndentedOptions()));
		}

		TEST_METHOD(SchemaPlacement)
		{
			auto schema = MakeBonSchema({ BonField::ScalarArray("typed", BonScalarType::Int), BonField::ScalarArray("open"), BonField::Untyped("free") });
			auto ints = MakeBonScalarArray(BonScalarType::Int, { MakeBonLong(1) });
			Assert::AreEqual(std::string("<typed[@I],open[],free>{[{1}],[@I{1}],[@I{1}]}"), AssertRoundTrip(*MakeBonRecord(schema, { ints, ints, ints })));

			auto inner = MakeBonSchema({ BonField::Scalar("x", BonScalarType::Int) });
			auto outer = MakeBonSchema({ BonField::Untyped("r"), BonField::Untyped("a"), BonField::Record("n", inner), BonField::RecordArray("m", inner) });
			auto record = MakeBonRecord(outer, {
				MakeBonRecord(inner, { MakeBonLong(1) }),
				MakeBonRecordArray(inner, { MakeBonRecord(inner, { MakeBonLong(2) }) }),
				MakeBonRecord(inner, { MakeBonLong(3) }),
				MakeBonRecordArray(inner, { MakeBonRecord(inner, { MakeBonLong(4) }) }) });
			Assert::AreEqual(std::string("<r,a,n<x@I>,m[x@I]>{<x@I>{1},<x@I>[{2}],{3},[{4}]}"), AssertRoundTrip(*record));

			auto leaf = MakeBonSchema({ BonField::Untyped("v") });
			auto mid = MakeBonSchema({ BonField::RecordArray("leaves", leaf) });
			auto mids = MakeBonSchema({ BonField::Untyped("mids") });
			auto top = MakeBonRecordArray(mids, { MakeBonRecord(mids, {
				MakeBonRecordArray(mid, { MakeBonRecord(mid, { MakeBonRecordArray(leaf, { MakeBonRecord(leaf, { MakeBonLong(1) }) }) }) }) }) });
			BonWriterOptions options;
			options.indented = true;
			options.indentText = "  ";
			options.newLine = "\r\n";
			Assert::AreEqual(std::string("<mids>[\r\n  {<leaves[v]>[\r\n    {[\r\n      {1}\r\n    ]}\r\n  ]}\r\n]\r\n"), AssertRoundTrip(*top, options));
		}

		TEST_METHOD(Literals)
		{
			const std::pair<double, const char*> doubles[] = {
				{ 24.0, "24.0" }, { -0.0, "-0.0" }, { 0.0, "0.0" }, { 0.5, "0.5" }, { -1.0, "-1.0" }, { 0.1, "0.1" },
				{ 3.14159265, "3.14159265" }, { 1e20, "100000000000000000000.0" }, { 1.5e-7, "0.00000015" }, { 123456.789e3, "123456789.0" },
			};
			auto floatSchema = MakeBonSchema({ BonField::Scalar("f", BonScalarType::Float) });
			for (const auto& [value, text] : doubles) {
				Assert::AreEqual(std::string("<f@F>{") + text + "}", AssertRoundTrip(*MakeBonRecord(floatSchema, { MakeBonDouble(value) })));
			}
			for (double value : { (std::numeric_limits<double>::max)(), std::numeric_limits<double>::lowest(), std::numeric_limits<double>::denorm_min(),
				-std::numeric_limits<double>::denorm_min(), (std::numeric_limits<double>::min)(), 3.141592653589793, 1.0 / 3.0 }) {
				auto text = AssertRoundTrip(*MakeBonRecord(floatSchema, { MakeBonDouble(value) }));
				Assert::AreEqual(std::string::npos, text.find('e'));
				auto parsed = std::dynamic_pointer_cast<IBonRecord>(BonParser::Parse(text));
				Assert::AreEqual(value, std::dynamic_pointer_cast<IBonDouble>(parsed->At(0))->Value());
			}

			auto untyped = MakeBonSchema({ BonField::Untyped("a"), BonField::Untyped("b"), BonField::Untyped("c"), BonField::Untyped("d"), BonField::Untyped("e") });
			Assert::AreEqual(std::string("<a,b,c,d,e>{-9223372036854775808,9223372036854775807,0,t,f}"), AssertRoundTrip(*MakeBonRecord(untyped, {
				MakeBonLong((std::numeric_limits<std::int64_t>::min)()), MakeBonLong((std::numeric_limits<std::int64_t>::max)()),
				MakeBonInt(0), MakeBonBool(true), MakeBonBool(false) })));

			auto stringSchema = MakeBonSchema({ BonField::Scalar("s", BonScalarType::String) });
			const std::pair<std::string, std::string> strings[] = {
				{ "", "\"\"" }, { "\"", "\"\"\"\"" }, { "say \"hello\"", "\"say \"\"hello\"\"\"" }, { "a\\b", "\"a\\b\"" },
				{ "#{ not a comment }#", "\"#{ not a comment }#\"" }, { "line1\r\nline2\n\t", "\"line1\r\nline2\n\t\"" },
				{ U8(u8"札幌市　😀"), U8(u8"\"札幌市　😀\"") },
			};
			for (const auto& [value, text] : strings) {
				auto record = MakeBonRecord(stringSchema, { MakeBonString(value) });
				Assert::AreEqual("<s@S>{" + text + "}", AssertRoundTrip(*record));
				auto parsed = std::dynamic_pointer_cast<IBonRecord>(BonParser::Parse(BonWriter::Write(*record)));
				Assert::AreEqual(value, std::dynamic_pointer_cast<IBonString>(parsed->At(0))->Value());
			}
		}

		TEST_METHOD(UnsignedIntegers)
		{
			auto schema = MakeBonSchema({ BonField::Scalar("u", BonScalarType::UInt), BonField::ScalarArray("list", BonScalarType::UInt),
				BonField::ScalarArray("any"), BonField::Untyped("v") });
			auto record = MakeBonRecord(schema, {
				MakeBonULong((std::numeric_limits<std::uint64_t>::max)()),
				MakeBonScalarArray(BonScalarType::UInt, { MakeBonULong(0), nullptr, MakeBonULong(9223372036854775808ull) }),
				MakeBonScalarArray(BonScalarType::UInt, { MakeBonULong(1) }),
				MakeBonScalarArray(BonScalarType::UInt, {}) });
			// C# の WriterTest と同じテキスト
			Assert::AreEqual(std::string("<u@U,list[@U],any[],v>{18446744073709551615,[{0}{}{9223372036854775808}],[@U{1}],[@U]}"),
				AssertRoundTrip(*record));
			AssertRoundTrip(*record, IndentedOptions());
			auto reparsed = std::dynamic_pointer_cast<IBonRecord>(BonParser::Parse(BonWriter::Write(*record)));
			Assert::AreEqual((std::numeric_limits<std::uint64_t>::max)(), std::dynamic_pointer_cast<IBonULong>(reparsed->At("u"))->Value());
			Assert::IsTrue(std::dynamic_pointer_cast<IBonScalarArray>(reparsed->At("v"))->ElementType() == BonScalarType::UInt);

			// 利用者が実装したコンテナでも、型注釈 U のない位置の符号なし整数は書き出さない
			auto untyped = MakeBonSchema({ BonField::Untyped("v") });
			Assert::ExpectException<std::invalid_argument>([&] { BonWriter::Write(InconsistentRecord(untyped, { MakeBonULong(1) })); });
			auto typed = MakeBonSchema({ BonField::Scalar("v", BonScalarType::Int) });
			Assert::ExpectException<std::invalid_argument>([&] { BonWriter::Write(InconsistentRecord(typed, { MakeBonULong(1) })); });
			auto unsignedField = MakeBonSchema({ BonField::Scalar("v", BonScalarType::UInt) });
			Assert::ExpectException<std::invalid_argument>([&] { BonWriter::Write(InconsistentRecord(unsignedField, { MakeBonLong(1) })); });
			InconsistentScalarArray loose({ MakeBonULong(1) });
			Assert::ExpectException<std::invalid_argument>([&] {
				BonWriter::Write(InconsistentRecord(untyped, { std::make_shared<InconsistentScalarArray>(loose) })); });
		}

		TEST_METHOD(RejectsValuesThatCannotBeWritten)
		{
			auto untyped = MakeBonSchema({ BonField::Untyped("v") });
			Assert::ExpectException<std::invalid_argument>([] { BonWriter::Write(*MakeBonLong(1)); });
			Assert::ExpectException<std::invalid_argument>([] { BonWriter::Write(*MakeBonScalarArray(BonScalarType::Int, { MakeBonLong(1) })); });
			for (double bad : { std::numeric_limits<double>::quiet_NaN(), std::numeric_limits<double>::infinity(), -std::numeric_limits<double>::infinity() }) {
				Assert::ExpectException<std::invalid_argument>([&] { BonWriter::Write(*MakeBonRecord(untyped, { MakeBonDouble(bad) })); });
			}
			for (const auto& bad : { std::string("a\0b", 3), std::string("\xC3"), std::string("\xC0\x80"), std::string("\xED\xA0\x80"), std::string("\xFF") }) {
				Assert::ExpectException<std::invalid_argument>([&] { BonWriter::Write(*MakeBonRecord(untyped, { MakeBonString(bad) })); });
			}

			// 利用者が実装したコンテナでも、読み込めないテキストは書き出さない
			auto typed = MakeBonSchema({ BonField::Scalar("v", BonScalarType::Int) });
			Assert::ExpectException<std::invalid_argument>([&] { BonWriter::Write(InconsistentRecord(typed, { MakeBonString("1") })); });
			Assert::ExpectException<std::invalid_argument>([&] { BonWriter::Write(InconsistentRecord(typed, { MakeBonLong(1), MakeBonLong(2) })); });
			Assert::ExpectException<std::invalid_argument>([&] { BonWriter::Write(InconsistentRecord(nullptr, {})); });
			auto arrayField = MakeBonSchema({ BonField::ScalarArray("v", BonScalarType::Int) });
			Assert::ExpectException<std::invalid_argument>([&] {
				BonWriter::Write(InconsistentRecord(arrayField, { MakeBonScalarArray(std::nullopt, { MakeBonString("x") }) })); });

			BonWriterOptions badIndent;
			badIndent.indentText = "x";
			Assert::ExpectException<std::invalid_argument>([&] { BonWriter::Write(*MakeBonRecord(untyped, {}), badIndent); });
			BonWriterOptions badNewLine;
			badNewLine.newLine = "\r";
			Assert::ExpectException<std::invalid_argument>([&] { BonWriter::Write(*MakeBonRecord(untyped, {}), badNewLine); });

			// 失敗したときは何も書き出さない
			std::ostringstream stream;
			Assert::ExpectException<std::invalid_argument>([&] {
				BonWriter::Write(stream, *MakeBonRecord(MakeBonSchema({ BonField::Untyped("a"), BonField::Untyped("b") }),
					{ MakeBonLong(1), MakeBonDouble(std::numeric_limits<double>::quiet_NaN()) })); });
			Assert::IsTrue(stream.str().empty());
		}

		TEST_METHOD(StreamAndFile)
		{
			auto value = BonParser::ParseFile(ExamplePath("001.bon").string());
			const auto expected = BonWriter::Write(*value, IndentedOptions());
			Assert::IsTrue(expected.compare(0, 3, "\xEF\xBB\xBF") != 0);

			std::ostringstream stream;
			BonWriter::Write(stream, *value, IndentedOptions());
			Assert::AreEqual(expected, stream.str());

			auto path = std::filesystem::temp_directory_path() / "bon-writer-native-test.bon";
			BonWriter::WriteFile(path.string(), *value, IndentedOptions());
			std::ifstream file(path, std::ios::binary);
			std::string written((std::istreambuf_iterator<char>(file)), std::istreambuf_iterator<char>());
			file.close();
			Assert::AreEqual(expected, written);
			Assert::AreEqual(expected, BonWriter::Write(*BonParser::ParseFile(path.string()), IndentedOptions()));
			std::filesystem::remove(path);

			Assert::ExpectException<std::ios_base::failure>([&] {
				BonWriter::WriteFile((std::filesystem::temp_directory_path() / "no-such-dir-bon" / "x.bon").string(), *value); });
		}
	};
}
